using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using BMachine.SDK;
using BMachine.Core.Security;

namespace BMachine.Core.Database;

/// <summary>
/// Single key/value store for the whole process.
/// Opening a SqliteConnection and deserializing JSON on every UI read made
/// navigation and startup repeat the same queries; one shared instance keeps a
/// small read-through cache and invalidates it on every write.
/// </summary>
public class DatabaseService : IDatabase, IActivityService
{
    private readonly string _connectionString;
    private readonly ISecureCredentialStore _secureCredentialStore;
    private readonly SemaphoreSlim _credentialGate = new(1, 1);
    private readonly ConcurrentDictionary<string, string?> _cache = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<string, DatabaseService> SharedInstances = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>One shared instance per database path (startup, dashboard, toolbox reuse the same cache).</summary>
    public static DatabaseService Shared
    {
        get
        {
            var dbPath = BMachine.Core.Platform.PlatformServiceFactory.Get().GetAppDataDirectory();
            var path = Path.Combine(dbPath, "BMachine.db");
            return SharedInstances.GetOrAdd(path, p => new DatabaseService(p));
        }
    }

    public DatabaseService(string databasePath = "BMachine.db")
    {
        _secureCredentialStore = SecureCredentialStore.CreateForCurrentPlatform();
        // Use Platform Service to get persistent app data path
        var platform = BMachine.Core.Platform.PlatformServiceFactory.Get();
        var appData = platform.GetAppDataDirectory();

        var fullPath = Path.IsPathRooted(databasePath) ? databasePath : Path.Combine(appData, databasePath);
        DatabasePath = fullPath;

        // DefaultTimeout: kalau proses lain memegang BMachine.db, penulis
        // menunggu berbatas (15s) lalu gagal jelas. Dulu tanpa ini splash
        // nyangkut selamanya di "Menghubungkan Database SQLite...".
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = fullPath,
            DefaultTimeout = 15,
        }.ToString();
        InitializeDatabase();
    }

    public string DatabasePath { get; private set; }

    /// <summary>Mengisi cache baca banyak key dalam satu query.</summary>
    public async Task PreloadKeysAsync(IEnumerable<string> keys)
    {
        var wanted = keys.Where(k => !IsTrelloSecret(k) && !_cache.ContainsKey(k)).Distinct(StringComparer.Ordinal).ToList();
        if (wanted.Count == 0) return;
        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync();
        var command = connection.CreateCommand();
        var names = new List<string>();
        for (var i = 0; i < wanted.Count; i++)
        {
            var name = "$k" + i;
            names.Add(name);
            command.Parameters.AddWithValue(name, wanted[i]);
        }
        command.CommandText = $"SELECT Key, Value FROM KeyValueStore WHERE Key IN ({string.Join(",", names)})";
        var found = new HashSet<string>(StringComparer.Ordinal);
        using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var key = reader.GetString(0);
            _cache[key] = reader.GetString(1);
            found.Add(key);
        }
        foreach (var key in wanted) if (!found.Contains(key)) _cache[key] = null;
    }

    /// <summary>Warm the read cache for every small non-secret setting in one query.
    /// Avalonia startup reads ~150 settings across Dashboard/Settings; with cold cache
    /// each one opens its own SQLite connection on the UI thread and adds up to seconds
    /// of first-launch jank.</summary>
    public async Task PreloadSmallKeysAsync(int maxValueLength = 20000)
    {
        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync();
        var command = connection.CreateCommand();
        command.CommandText = "SELECT Key, Value FROM KeyValueStore WHERE length(Value) <= $max";
        command.Parameters.AddWithValue("$max", maxValueLength);
        using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var key = reader.GetString(0);
            if (IsTrelloSecret(key) || IsSensitiveSettingKey(key)) continue;
            _cache[key] = reader.GetString(1);
        }
    }

    private static bool IsSensitiveSettingKey(string key) =>
        key.Contains("Password", StringComparison.OrdinalIgnoreCase) ||
        key.Contains("Secret", StringComparison.OrdinalIgnoreCase) ||
        key.Contains("Credential", StringComparison.OrdinalIgnoreCase) ||
        key.EndsWith("OvpnUsername", StringComparison.OrdinalIgnoreCase);

    /// <summary>Membuang semua nilai tersimpan dari cache baca; dipakai setelah menulis langsung ke DB.</summary>
    public void InvalidateCache() => _cache.Clear();

    private void InitializeDatabase()
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        // WAL: pembaca tidak diblokir penulis. Best-effort: kalau DB sedang
        // terkunci proses lain, jangan gagalkan startup.
        try
        {
            using var pragma = connection.CreateCommand();
            pragma.CommandText = "PRAGMA journal_mode=WAL;";
            pragma.ExecuteNonQuery();
        }
        catch { }

        // Clear Cache on Startup (Session-based)
        // We only clear entries that are marked as 'Cache' type or have specific keys if we want to be selective.
        // But user asked for "cache expiry saat aplikasi close". Since persistence is needed for "offline fallback",
        // actually we should NOT clear it immediately on startup if we want to show last valid data until we fetch new one?
        // Wait, User said: "cache expiry muungkin dibuat saat jam 12 malam saja mungkin, atau saat aplikasi di close saja ya?"
        // Me: "Saya akan set agar Persistent (tetap ada meski di-close) tapi di-refresh otomatis saat App dibuka."
        // So I will NOT clear it here. I will let the Service layer overwrite it.
        // But I will add the Table Create command just to be sure it matches.

        var command = connection.CreateCommand();
        command.CommandText = @"
            CREATE TABLE IF NOT EXISTS KeyValueStore (
                Key TEXT PRIMARY KEY,
                Value TEXT NOT NULL,
                Type TEXT NOT NULL,
                UpdatedAt TEXT DEFAULT CURRENT_TIMESTAMP
            );
            
            CREATE TABLE IF NOT EXISTS Activities (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                UserId TEXT,
                Type TEXT,
                Title TEXT,
                Description TEXT,
                CreatedAt TEXT DEFAULT CURRENT_TIMESTAMP
            );
        ";
        command.ExecuteNonQuery();
    }

    public async Task<T?> GetAsync<T>(string key) where T : class
    {
        if (IsTrelloSecret(key))
        {
            if (typeof(T) != typeof(string))
                throw new InvalidOperationException("Trello secrets can only be read as strings from the OS credential vault.");

            var secret = await GetTrelloSecretAsync(key);
            return secret is null ? null : (T)(object)secret;
        }

        if (_cache.TryGetValue(key, out var cached))
        {
            if (cached is null) return null;
            try { return JsonSerializer.Deserialize<T>(cached); }
            catch { return null; }
        }

        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync();

        var command = connection.CreateCommand();
        command.CommandText = "SELECT Value FROM KeyValueStore WHERE Key = $key";
        command.Parameters.AddWithValue("$key", key);

        var result = await command.ExecuteScalarAsync();
        if (result is string json)
        {
                _cache[key] = json;
                try
            {
                return JsonSerializer.Deserialize<T>(json);
            }
            catch
            {
                return null;
            }
        }
        _cache[key] = null;
        return null;
    }

    public async Task SetAsync<T>(string key, T value) where T : class
    {
        if (IsTrelloSecret(key))
        {
            if (value is not null && value is not string)
                throw new ArgumentException("Trello secrets must be stored as strings.", nameof(key));

            await _credentialGate.WaitAsync();
            try
            {
                var secret = value as string;
                if (string.IsNullOrEmpty(secret))
                    await _secureCredentialStore.DeleteAsync(key);
                else
                    await _secureCredentialStore.SetAsync(key, secret);

                await DeleteLegacyValueAsync(key);
            }
            finally
            {
                _credentialGate.Release();
            }
            return;
        }

        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync();

        var json = JsonSerializer.Serialize(value);
        var type = typeof(T).FullName ?? "Unknown";

        var command = connection.CreateCommand();
        command.CommandText = @"
            INSERT INTO KeyValueStore (Key, Value, Type, UpdatedAt) 
            VALUES ($key, $value, $type, CURRENT_TIMESTAMP)
            ON CONFLICT(Key) DO UPDATE SET 
                Value = excluded.Value, 
                Type = excluded.Type, 
                UpdatedAt = excluded.UpdatedAt;";

        command.Parameters.AddWithValue("$key", key);
        command.Parameters.AddWithValue("$value", json);
        command.Parameters.AddWithValue("$type", type);

        await command.ExecuteNonQueryAsync();
        _cache[key] = json;
    }

    public async Task DeleteAsync(string key)
    {
        if (IsTrelloSecret(key))
        {
            await _credentialGate.WaitAsync();
            try
            {
                await _secureCredentialStore.DeleteAsync(key);
                await DeleteLegacyValueAsync(key);
            }
            finally
            {
                _credentialGate.Release();
            }
            return;
        }

        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync();

        var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM KeyValueStore WHERE Key = $key";
        command.Parameters.AddWithValue("$key", key);

        await command.ExecuteNonQueryAsync();
        _cache.TryRemove(key, out _);
    }

    private async Task<string?> GetTrelloSecretAsync(string key)
    {
        await _credentialGate.WaitAsync();
        try
        {
            var secret = await _secureCredentialStore.GetAsync(key);
            if (secret is not null)
            {
                await DeleteLegacyValueAsync(key);
                return secret;
            }

            var legacyJson = await ReadLegacyValueAsync(key);
            if (legacyJson is null) return null;

            string? legacySecret;
            try { legacySecret = JsonSerializer.Deserialize<string>(legacyJson); }
            catch { return null; }
            if (string.IsNullOrEmpty(legacySecret))
            {
                await DeleteLegacyValueAsync(key);
                return legacySecret;
            }

            // Do not return or retain a legacy value until its OS-vault write succeeds.
            await _secureCredentialStore.SetAsync(key, legacySecret);
            await DeleteLegacyValueAsync(key);
            return legacySecret;
        }
        finally
        {
            _credentialGate.Release();
        }
    }

    private async Task<string?> ReadLegacyValueAsync(string key)
    {
        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync();
        var command = connection.CreateCommand();
        command.CommandText = "SELECT Value FROM KeyValueStore WHERE Key = $key";
        command.Parameters.AddWithValue("$key", key);
        return await command.ExecuteScalarAsync() as string;
    }

    private async Task DeleteLegacyValueAsync(string key)
    {
        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync();
        var secureDelete = connection.CreateCommand();
        secureDelete.CommandText = "PRAGMA secure_delete = ON";
        await secureDelete.ExecuteNonQueryAsync();
        var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM KeyValueStore WHERE Key = $key";
        command.Parameters.AddWithValue("$key", key);
        await command.ExecuteNonQueryAsync();

        var journalModeCommand = connection.CreateCommand();
        journalModeCommand.CommandText = "PRAGMA journal_mode";
        var journalMode = (await journalModeCommand.ExecuteScalarAsync()) as string;
        if (string.Equals(journalMode, "wal", StringComparison.OrdinalIgnoreCase))
        {
            var checkpoint = connection.CreateCommand();
            checkpoint.CommandText = "PRAGMA wal_checkpoint(TRUNCATE)";
            await checkpoint.ExecuteNonQueryAsync();
        }
    }

    private static bool IsTrelloSecret(string key) =>
        string.Equals(key, "Trello.ApiKey", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(key, "Trello.Token", StringComparison.OrdinalIgnoreCase);

    // This is a naive implementation of Query for InMemory filtering
    // Ideally we map predicates to SQL but that's complex for generic key-value
    public async Task<IEnumerable<T>> QueryAsync<T>(Func<T, bool> predicate) where T : class
    {
        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync();

        var command = connection.CreateCommand();
        command.CommandText = "SELECT Value FROM KeyValueStore WHERE Type = $type AND LOWER(Key) NOT IN ('trello.apikey', 'trello.token')";
        command.Parameters.AddWithValue("$type", typeof(T).FullName ?? "Unknown");

        var results = new List<T>();
        using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var json = reader.GetString(0);
            try
            {
                var item = JsonSerializer.Deserialize<T>(json);
                if (item != null && predicate(item))
                {
                    results.Add(item);
                }
            }
            catch { /* Ignore serialization errors */ }
        }

        return results;
    }

    // IActivityService Implementation
    public async Task LogAsync(string type, string title, string description)
    {
        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync();

        var command = connection.CreateCommand();
        command.CommandText = @"
            INSERT INTO Activities (Type, Title, Description, CreatedAt)
            VALUES ($type, $title, $description, CURRENT_TIMESTAMP)";

        command.Parameters.AddWithValue("$type", type);
        command.Parameters.AddWithValue("$title", title);
        command.Parameters.AddWithValue("$description", description);

        await command.ExecuteNonQueryAsync();
    }

    public async Task<int> GetCountAsync(string type)
    {
        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync();

        var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM Activities WHERE Type = $type";
        command.Parameters.AddWithValue("$type", type);

        var result = await command.ExecuteScalarAsync();
        return Convert.ToInt32(result);
    }

    public async Task<IEnumerable<ActivityLog>> GetRecentAsync(int count = 10)
    {
        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync();

        var command = connection.CreateCommand();
        command.CommandText = "SELECT Id, Type, Title, Description, CreatedAt FROM Activities ORDER BY Id DESC LIMIT $limit";
        command.Parameters.AddWithValue("$limit", count);

        var results = new List<ActivityLog>();
        using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            results.Add(new ActivityLog
            {
                Id = reader.GetInt32(0),
                Type = reader.GetString(1),
                Title = reader.GetString(2),
                Description = reader.GetString(3),
                CreatedAt = DateTime.Parse(reader.GetString(4))
            });
        }
        return results;
    }
    public async Task ClearAsync()
    {
        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync();

        var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM Activities";
        await command.ExecuteNonQueryAsync();
    }
}