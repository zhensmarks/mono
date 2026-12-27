using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace BMachine.UI.Services;

public sealed record PhoneFileInfo(string Name, long Size, long Modified);
public sealed record PhoneNoteInfo(string Id, string Text, long Created);

/// <summary>
/// Phone Transfer ala Luna Land: server HTTP lokal (Wi-Fi yang sama), token pairing
/// tersimpan permanen, QR di Dynamic Island, upload/download file langsung dan catatan.
/// Semua file mengalir peer-to-peer di LAN; tidak ada cloud.
/// </summary>
public sealed class PhoneTransferService
{
    public static PhoneTransferService Current { get; } = new();

    private const int PreferredPort = 51820;
    private const long MaxUploadBytes = 4L * 1024 * 1024 * 1024;
    private readonly object _gate = new();
    private TcpListener? _listener;
    private CancellationTokenSource? _cts;
    private Task? _loop;
    private string _key = "";
    private string _url = "";
    private int _port;
    private bool _enabled;

    private sealed class ConfigFile
    {
        public string Key { get; set; } = "";
        public bool Enabled { get; set; }
    }

    public event Action<string>? FileReceived;
    public event Action<string>? NoteReceived;

    /// <summary>Test-only override; null memakai folder data aplikasi.</summary>
    public string? DataDirectoryOverride { get; set; }

    public bool IsRunning { get { lock (_gate) return _listener is not null; } }
    public bool IsEnabled { get { lock (_gate) return _enabled; } }
    public string CurrentUrl { get { lock (_gate) return _url; } }
    public string CurrentKey { get { lock (_gate) return _key; } }
    public int CurrentPort { get { lock (_gate) return _port; } }

    public string RootDirectory
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(DataDirectoryOverride)) return Path.Combine(DataDirectoryOverride!, "phone-transfer");
            string appData;
            try { appData = BMachine.Core.Platform.PlatformServiceFactory.Get().GetAppDataDirectory(); }
            catch { appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BMachine"); }
            return Path.Combine(appData, "phone-transfer");
        }
    }

    private string ShelfDirectory => Path.Combine(RootDirectory, "shelf");
    private string InboxDirectory => Path.Combine(RootDirectory, "inbox");
    private string ConfigPath => Path.Combine(RootDirectory, "config.json");
    private string NotesPath => Path.Combine(RootDirectory, "notes.json");

    public static string RootFor(string? appDataRoot)
    {
        if (string.IsNullOrWhiteSpace(appDataRoot)) return Current.RootDirectory;
        return Path.Combine(appDataRoot, "phone-transfer");
    }

    /// <summary>Otomatis aktifkan server bila sebelumnya user menyalakan pairing.</summary>
    public void EnsureStartedIfEnabled()
    {
        if (!OperatingSystem.IsWindows()) return;
        lock (_gate)
        {
            var config = LoadConfigLocked();
            if (!config.Enabled) return;
        }
        Start();
    }

    public string Start()
    {
        if (!OperatingSystem.IsWindows()) return "";
        lock (_gate)
        {
            if (_listener is not null) return _url;
            Directory.CreateDirectory(ShelfDirectory);
            Directory.CreateDirectory(InboxDirectory);
            var config = LoadConfigLocked();
            if (string.IsNullOrWhiteSpace(config.Key) || config.Key.Length < 16)
            {
                config.Key = NewKey();
                SaveConfigLocked(config);
            }
            _key = config.Key;
            TcpListener listener;
            try
            {
                listener = new TcpListener(IPAddress.Any, PreferredPort);
                listener.Start();
            }
            catch (SocketException)
            {
                listener = new TcpListener(IPAddress.Any, 0);
                listener.Start();
            }
            _listener = listener;
            _port = ((IPEndPoint)listener.LocalEndpoint).Port;
            _url = BuildUrl(_key, _port);
            _enabled = true;
            config.Enabled = true;
            SaveConfigLocked(config);
            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            _loop = Task.Run(() => AcceptLoopAsync(listener, token));
            return _url;
        }
    }

    public void Stop()
    {
        lock (_gate)
        {
            _enabled = false;
            var config = LoadConfigLocked();
            if (!string.IsNullOrWhiteSpace(_key)) config.Key = _key;
            config.Enabled = false;
            SaveConfigLocked(config);
            _cts?.Cancel();
            try { _listener?.Stop(); } catch { }
            _listener = null;
            _url = "";
            _port = 0;
        }
    }

    public string ResetPairing()
    {
        lock (_gate)
        {
            var config = LoadConfigLocked();
            config.Key = NewKey();
            config.Enabled = _enabled || config.Enabled;
            SaveConfigLocked(config);
            _key = config.Key;
            if (_listener is not null) _url = BuildUrl(_key, _port);
            return _url;
        }
    }

    public IReadOnlyList<PhoneFileInfo> ListShelf(string? appDataRoot = null) => ListFiles(ShelfDirectoryFor(appDataRoot));
    public IReadOnlyList<PhoneFileInfo> ListInbox() => ListFiles(InboxDirectory);
    public IReadOnlyList<PhoneNoteInfo> ListNotes() => LoadNotes();

    private string ShelfDirectoryFor(string? appDataRoot) =>
        string.IsNullOrWhiteSpace(appDataRoot) ? ShelfDirectory : Path.Combine(RootFor(appDataRoot), "shelf");

    public string? AddToShelf(string sourcePath, string? appDataRoot = null)
    {
        if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath)) return null;
        var shelf = ShelfDirectoryFor(appDataRoot);
        Directory.CreateDirectory(shelf);
        var name = UniqueName(shelf, Sanitize(Path.GetFileName(sourcePath)));
        var destination = Path.Combine(shelf, name);
        try
        {
            File.Copy(sourcePath, destination, overwrite: false);
            return name;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    private static string NewKey() => Guid.NewGuid().ToString("N");

    private string BuildUrl(string key, int port) => $"http://{LanAddress()}:{port}/{key}/";

    private static string LanAddress()
    {
        try
        {
            var candidates = NetworkInterface.GetAllNetworkInterfaces()
                .Where(nic => nic.OperationalStatus == OperationalStatus.Up &&
                              nic.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel))
                .SelectMany(nic => nic.GetIPProperties().UnicastAddresses
                    .Where(addr => addr.Address.AddressFamily == AddressFamily.InterNetwork)
                    .Select(addr => addr.Address.ToString()))
                .Where(ip => !ip.StartsWith("127.") && !ip.StartsWith("169.254."))
                .Distinct()
                .ToArray();
            return candidates.FirstOrDefault(ip => ip.StartsWith("192.168."))
                ?? candidates.FirstOrDefault(ip => ip.StartsWith("10."))
                ?? candidates.FirstOrDefault(ip => ip.StartsWith("172."))
                ?? candidates.FirstOrDefault()
                ?? "127.0.0.1";
        }
        catch { return "127.0.0.1"; }
    }

    private ConfigFile LoadConfigLocked()
    {
        try
        {
            if (File.Exists(ConfigPath))
                return JsonSerializer.Deserialize<ConfigFile>(File.ReadAllText(ConfigPath, Encoding.UTF8),
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new ConfigFile();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
        return new ConfigFile();
    }

    private void SaveConfigLocked(ConfigFile config)
    {
        try
        {
            Directory.CreateDirectory(RootDirectory);
            var tmp = ConfigPath + ".next";
            File.WriteAllText(tmp, JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true }), Encoding.UTF8);
            File.Move(tmp, ConfigPath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static IReadOnlyList<PhoneFileInfo> ListFiles(string dir)
    {
        if (!Directory.Exists(dir)) return Array.Empty<PhoneFileInfo>();
        try
        {
            return new DirectoryInfo(dir).EnumerateFiles()
                .Where(f => !f.Name.EndsWith(".part", StringComparison.OrdinalIgnoreCase) && !f.Name.StartsWith("."))
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .Take(200)
                .Select(f => new PhoneFileInfo(f.Name, f.Length, new DateTimeOffset(f.LastWriteTimeUtc).ToUnixTimeSeconds()))
                .ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return Array.Empty<PhoneFileInfo>(); }
    }

    private IReadOnlyList<PhoneNoteInfo> LoadNotes()
    {
        try
        {
            if (File.Exists(NotesPath))
                return JsonSerializer.Deserialize<List<PhoneNoteInfo>>(File.ReadAllText(NotesPath, Encoding.UTF8)) ?? new();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
        return new List<PhoneNoteInfo>();
    }

    private void SaveNotes(List<PhoneNoteInfo> notes)
    {
        try
        {
            Directory.CreateDirectory(RootDirectory);
            var tmp = NotesPath + ".next";
            File.WriteAllText(tmp, JsonSerializer.Serialize(notes, new JsonSerializerOptions { WriteIndented = true }), Encoding.UTF8);
            File.Move(tmp, NotesPath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static string Sanitize(string? name)
    {
        var clean = Path.GetFileName(name ?? "").Trim();
        foreach (var c in Path.GetInvalidFileNameChars()) clean = clean.Replace(c, '_');
        if (clean.Length == 0 || clean is "." or "..") clean = "file-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss");
        return clean.Length > 180 ? clean[..180] : clean;
    }

    private static string UniqueName(string dir, string name)
    {
        if (!File.Exists(Path.Combine(dir, name))) return name;
        var stem = Path.GetFileNameWithoutExtension(name);
        var ext = Path.GetExtension(name);
        for (var i = 1; i < 10000; i++)
        {
            var candidate = $"{stem} ({i}){ext}";
            if (!File.Exists(Path.Combine(dir, candidate))) return candidate;
        }
        return $"{stem}-{Guid.NewGuid():N}{ext}";
    }

    private async Task AcceptLoopAsync(TcpListener listener, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await listener.AcceptTcpClientAsync(ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { break; }
            catch (ObjectDisposedException) { break; }
            catch (SocketException) { if (ct.IsCancellationRequested) break; continue; }
            _ = Task.Run(() => HandleClientAsync(client, ct), ct);
        }
    }

    private sealed class HttpRequest
    {
        public string Method = "GET";
        public string Target = "/";
        public Dictionary<string, string> Headers = new(StringComparer.OrdinalIgnoreCase);
        public MemoryStream InitialBody = new();
        public long ContentLength;
    }

    private static async Task<HttpRequest?> ReadRequestAsync(NetworkStream stream, CancellationToken ct)
    {
        var header = new MemoryStream();
        var buffer = new byte[8192];
        var findFrom = 0;
        var headerEnd = -1;
        while (headerEnd < 0)
        {
            var read = await stream.ReadAsync(buffer, ct).ConfigureAwait(false);
            if (read <= 0) return null;
            header.Write(buffer, 0, read);
            if (header.Length > 64 * 1024) return null;
            var data = header.GetBuffer();
            var length = (int)header.Length;
            for (var i = Math.Max(0, findFrom - 3); i + 3 < length; i++)
            {
                if (data[i] == 13 && data[i + 1] == 10 && data[i + 2] == 13 && data[i + 3] == 10)
                {
                    headerEnd = i;
                    break;
                }
            }
            findFrom = length;
        }
        var all = header.ToArray();
        var headText = Encoding.ASCII.GetString(all, 0, headerEnd);
        var lines = headText.Split("\r\n");
        if (lines.Length == 0) return null;
        var parts = lines[0].Split(' ');
        if (parts.Length < 2) return null;
        var request = new HttpRequest { Method = parts[0].ToUpperInvariant(), Target = parts[1] };
        for (var i = 1; i < lines.Length; i++)
        {
            var colon = lines[i].IndexOf(':');
            if (colon <= 0) continue;
            request.Headers[lines[i][..colon].Trim()] = lines[i][(colon + 1)..].Trim();
        }
        if (request.Headers.TryGetValue("Content-Length", out var lengthText) && long.TryParse(lengthText, out var declaredLength) && declaredLength >= 0)
            request.ContentLength = declaredLength;
        var bodyStart = headerEnd + 4;
        if (bodyStart < all.Length)
            request.InitialBody.Write(all, bodyStart, all.Length - bodyStart);
        return request;
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken ct)
    {
        try
        {
            using (client)
            {
                client.NoDelay = true;
                using var stream = client.GetStream();
                var request = await ReadRequestAsync(stream, ct).ConfigureAwait(false);
                if (request is null) return;
                var target = request.Target;
                if (!Uri.TryCreate("http://localhost" + (target.StartsWith('/') ? target : "/" + target), UriKind.Absolute, out var uri))
                {
                    await WriteTextAsync(stream, 400, "text/plain", "Bad Request", ct).ConfigureAwait(false);
                    return;
                }
                var path = Uri.UnescapeDataString(uri.AbsolutePath);
                var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
                if (segments.Length == 0 || !string.Equals(segments[0], _key, StringComparison.Ordinal))
                {
                    await WriteTextAsync(stream, 404, "text/plain", "Not Found", ct).ConfigureAwait(false);
                    return;
                }
                if (segments.Length == 1)
                {
                    if (!path.EndsWith('/'))
                    {
                        await WriteTextAsync(stream, 302, "text/plain", "", ct, ("Location", $"/{_key}/")).ConfigureAwait(false);
                        return;
                    }
                }
                var section = segments.Length > 1 ? segments[1] : "";
                if (section == "api" && segments.Length > 2)
                {
                    await HandleApiAsync(stream, request, segments, uri.Query, ct).ConfigureAwait(false);
                    return;
                }
                if (section == "app.js") { await WriteTextAsync(stream, 200, "application/javascript; charset=utf-8", AppJs, ct).ConfigureAwait(false); return; }
                if (section == "style.css") { await WriteTextAsync(stream, 200, "text/css; charset=utf-8", StyleCss, ct).ConfigureAwait(false); return; }
                if (section == "manifest.webmanifest")
                {
                    var manifest = JsonSerializer.Serialize(new Dictionary<string, object>
                    {
                        ["name"] = "BMachine Transfer", ["short_name"] = "BMachine", ["start_url"] = $"/{_key}/",
                        ["display"] = "standalone", ["background_color"] = "#0b0d12", ["theme_color"] = "#0b0d12"
                    });
                    await WriteTextAsync(stream, 200, "application/manifest+json", manifest, ct).ConfigureAwait(false);
                    return;
                }
                await WriteTextAsync(stream, 200, "text/html; charset=utf-8", PageHtml, ct).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
        {
            // Client menutup koneksi lebih awal atau server dihentikan.
        }
    }

    private async Task HandleApiAsync(NetworkStream stream, HttpRequest request, string[] segments, string query, CancellationToken ct)
    {
        var action = segments.Length > 2 ? segments[2] : "";
        if (request.Method == "GET" && action == "state")
        {
            await WriteJsonAsync(stream, 200, StateJson(), ct).ConfigureAwait(false);
            return;
        }
        if (request.Method == "GET" && action == "download" && segments.Length == 3)
        {
            var name = QueryValue(query, "name");
            var full = SafeChild(ShelfDirectory, name);
            if (full is null || !File.Exists(full)) { await WriteTextAsync(stream, 404, "text/plain", "Not Found", ct).ConfigureAwait(false); return; }
            await WriteFileAsync(stream, full, Sanitize(Path.GetFileName(full)), ct).ConfigureAwait(false);
            return;
        }
        if (request.Method == "POST" && action == "upload")
        {
            var name = Sanitize(QueryValue(query, "name"));
            if (request.ContentLength <= 0 || request.ContentLength > MaxUploadBytes)
            {
                await WriteJsonAsync(stream, 413, JsonSerializer.Serialize(new { ok = false, error = "File kosong/terlalu besar" }), ct).ConfigureAwait(false);
                return;
            }
            Directory.CreateDirectory(InboxDirectory);
            var finalName = UniqueName(InboxDirectory, name);
            var tmp = Path.Combine(InboxDirectory, "." + Guid.NewGuid().ToString("N") + ".part");
            var finalPath = Path.Combine(InboxDirectory, finalName);
            try
            {
                await using (var output = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
                {
                    var remaining = request.ContentLength;
                    if (request.InitialBody.Length > 0)
                    {
                        var initial = request.InitialBody.ToArray();
                        var take = (int)Math.Min(initial.Length, remaining);
                        await output.WriteAsync(initial.AsMemory(0, take), ct).ConfigureAwait(false);
                        remaining -= take;
                    }
                    var buffer = new byte[81920];
                    while (remaining > 0)
                    {
                        var read = await stream.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, remaining)), ct).ConfigureAwait(false);
                        if (read <= 0) break;
                        await output.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                        remaining -= read;
                    }
                    if (remaining != 0) throw new IOException("Upload terputus");
                }
                File.Move(tmp, finalPath, overwrite: false);
                try { FileReceived?.Invoke(finalName); } catch { }
                await WriteJsonAsync(stream, 200, JsonSerializer.Serialize(new { ok = true, name = finalName }), ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                try { File.Delete(tmp); } catch { }
                await WriteJsonAsync(stream, 500, JsonSerializer.Serialize(new { ok = false, error = "Gagal menyimpan file" }), ct).ConfigureAwait(false);
            }
            return;
        }
        if (request.Method == "POST" && action == "notes")
        {
            if (request.ContentLength > 8192) { await WriteTextAsync(stream, 413, "text/plain", "Too large", ct).ConfigureAwait(false); return; }
            var body = new byte[request.ContentLength];
            var filled = 0;
            if (request.InitialBody.Length > 0)
            {
                var initial = request.InitialBody.ToArray();
                var take = Math.Min(initial.Length, body.Length);
                Buffer.BlockCopy(initial, 0, body, 0, take);
                filled = take;
            }
            while (filled < body.Length)
            {
                var read = await stream.ReadAsync(body.AsMemory(filled, body.Length - filled), ct).ConfigureAwait(false);
                if (read <= 0) break;
                filled += read;
            }
            var text = Encoding.UTF8.GetString(body, 0, filled).Trim();
            if (text.Length == 0) { await WriteJsonAsync(stream, 400, "{\"ok\":false}", ct).ConfigureAwait(false); return; }
            var notes = LoadNotes().ToList();
            notes.Insert(0, new PhoneNoteInfo(Guid.NewGuid().ToString("N"), text.Length > 4000 ? text[..4000] : text,
                DateTimeOffset.UtcNow.ToUnixTimeSeconds()));
            if (notes.Count > 100) notes.RemoveRange(100, notes.Count - 100);
            SaveNotes(notes);
            try { NoteReceived?.Invoke(text); } catch { }
            await WriteJsonAsync(stream, 200, JsonSerializer.Serialize(new { ok = true }), ct).ConfigureAwait(false);
            return;
        }
        if (request.Method == "POST" && action == "delete")
        {
            var name = SafeChild(InboxDirectory, QueryValue(query, "name"));
            if (name is not null && File.Exists(name)) { try { File.Delete(name); } catch { } }
            await WriteJsonAsync(stream, 200, "{\"ok\":true}", ct).ConfigureAwait(false);
            return;
        }
        await WriteTextAsync(stream, 404, "text/plain", "Not Found", ct).ConfigureAwait(false);
    }

    private string StateJson()
    {
        var payload = new
        {
            shelf = ListShelf(),
            inbox = ListInbox(),
            notes = ListNotes()
        };
        return JsonSerializer.Serialize(payload);
    }

    private static string QueryValue(string query, string key)
    {
        foreach (var part in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = part.IndexOf('=');
            if (eq <= 0) continue;
            if (!string.Equals(Uri.UnescapeDataString(part[..eq]), key, StringComparison.OrdinalIgnoreCase)) continue;
            return Uri.UnescapeDataString(part[(eq + 1)..].Replace('+', ' '));
        }
        return "";
    }

    private static string? SafeChild(string directory, string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        var clean = Path.GetFileName(name);
        if (clean.Length == 0 || clean is "." or "..") return null;
        var full = Path.GetFullPath(Path.Combine(directory, clean));
        var root = Path.GetFullPath(directory);
        return full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ? full : null;
    }

    private static async Task WriteJsonAsync(NetworkStream stream, int status, string json, CancellationToken ct) =>
        await WriteTextAsync(stream, status, "application/json; charset=utf-8", json, ct).ConfigureAwait(false);

    private static async Task WriteTextAsync(NetworkStream stream, int status, string contentType, string body, CancellationToken ct,
        params (string Key, string Value)[] extra)
    {
        var bytes = Encoding.UTF8.GetBytes(body);
        var header = new StringBuilder();
        header.Append($"HTTP/1.1 {status} {StatusText(status)}\r\n");
        header.Append($"Content-Type: {contentType}\r\n");
        header.Append($"Content-Length: {bytes.Length}\r\n");
        header.Append("Cache-Control: no-store\r\nConnection: close\r\n");
        foreach (var (key, value) in extra) header.Append($"{key}: {value}\r\n");
        header.Append("\r\n");
        var head = Encoding.ASCII.GetBytes(header.ToString());
        await stream.WriteAsync(head, ct).ConfigureAwait(false);
        if (bytes.Length > 0) await stream.WriteAsync(bytes, ct).ConfigureAwait(false);
        await stream.FlushAsync(ct).ConfigureAwait(false);
    }

    private static async Task WriteFileAsync(NetworkStream stream, string path, string downloadName, CancellationToken ct)
    {
        var info = new FileInfo(path);
        var header = $"HTTP/1.1 200 OK\r\nContent-Type: application/octet-stream\r\nContent-Length: {info.Length}\r\n" +
                     $"Content-Disposition: attachment; filename=\"download\"; filename*=UTF-8''{Uri.EscapeDataString(downloadName)}\r\n" +
                     "Cache-Control: no-store\r\nConnection: close\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(header), ct).ConfigureAwait(false);
        await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 81920, true);
        await file.CopyToAsync(stream, 81920, ct).ConfigureAwait(false);
        await stream.FlushAsync(ct).ConfigureAwait(false);
    }

    private static string StatusText(int status) => status switch
    {
        200 => "OK", 302 => "Found", 400 => "Bad Request", 404 => "Not Found", 411 => "Length Required",
        413 => "Payload Too Large", 500 => "Internal Server Error", _ => "OK"
    };

    // Halaman web mandiri untuk HP (tanpa font/aset eksternal).
    private const string PageHtml = """
<!doctype html>
<html lang="id"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1,viewport-fit=cover">
<meta name="theme-color" content="#0b0d12"><link rel="manifest" href="manifest.webmanifest"><link rel="stylesheet" href="style.css">
<title>BMachine Transfer</title></head><body>
<main><header><div><div class="eyebrow">BMACHINE</div><h1>Transfer ke HP</h1><p class="muted">LAN lokal · tanpa cloud · maks 4 GB</p></div><span class="dot" id="status"></span></header>
<section class="card"><div class="row"><h2>File dari komputer</h2><button id="refresh" class="ghost">Muat ulang</button></div>
<div id="shelf" class="list"><div class="empty">Belum ada file. Taruh file lewat tombol + di Dynamic Island atau agent bridge.</div></div></section>
<section class="card"><h2>Kirim dari HP ke komputer</h2>
<label id="drop" class="drop"><input id="file" type="file" multiple hidden><span>Pilih file atau ketuk untuk upload</span></label>
<div id="progress" class="progress"></div><div id="inbox" class="list"></div></section>
<section class="card"><h2>Catatan / link</h2><div class="compose"><textarea id="note" rows="2" placeholder="Tempel link atau teks..."></textarea><button id="sendNote" class="primary">Kirim</button></div>
<div id="notes" class="list"></div></section></main>
<script src="app.js"></script></body></html>
""";

    private const string StyleCss = """
*{box-sizing:border-box}html,body{margin:0;background:#0b0d12;color:#f4f5f7;font:15px/1.45 system-ui,-apple-system,Segoe UI,Roboto,sans-serif}
main{max-width:760px;margin:0 auto;padding:20px 14px 48px}header{display:flex;justify-content:space-between;align-items:flex-start;gap:12px;margin-bottom:14px}
h1{font-size:24px;margin:2px 0 4px}h2{font-size:14px;margin:0 0 12px;letter-spacing:.02em}.eyebrow{font-size:10px;letter-spacing:.18em;color:#7f8ea3;font-weight:700}.muted{color:#8b98aa;font-size:12px;margin:0}
.card{background:#141924;border:1px solid #232b3a;border-radius:18px;padding:14px;margin:12px 0}.row{display:flex;justify-content:space-between;align-items:center;gap:8px}
button{border:0;border-radius:12px;padding:9px 13px;font:inherit;font-weight:600;cursor:pointer;background:#222b3a;color:#eef2f7}
button.primary{background:#6c8cff;color:#081020}button.ghost{background:transparent;border:1px solid #2b3547;color:#aebbd0}
.list{display:grid;gap:7px}.item{display:flex;align-items:center;justify-content:space-between;gap:10px;background:#0f141e;border:1px solid #1e2736;border-radius:12px;padding:10px 11px}
.item a{color:#dfe8ff;text-decoration:none;font-weight:600;overflow:hidden;text-overflow:ellipsis;white-space:nowrap}.item small{display:block;color:#7f8ea3;font-weight:400;font-size:11px}
.empty{color:#7f8ea3;font-size:13px;padding:8px 2px}.drop{display:flex;align-items:center;justify-content:center;min-height:92px;border:1.5px dashed #34435b;border-radius:14px;color:#b8c5d9;text-align:center;padding:12px;margin-bottom:8px;cursor:pointer}
.drop.over{border-color:#6c8cff;background:#151d2d}.progress{height:4px;background:#1d2635;border-radius:3px;overflow:hidden;margin:6px 0}.progress i{display:block;height:100%;background:#6c8cff;width:0}
.compose{display:flex;gap:8px}.compose textarea{flex:1;min-width:0;resize:vertical;background:#0f141e;color:#f4f5f7;border:1px solid #263044;border-radius:12px;padding:10px;font:inherit}
.indicator{width:9px;height:9px;border-radius:50%;background:#3b475a;margin-top:5px}.indicator.ok{background:#37d67a}.indicator.err{background:#ff5a5f}
.note{background:#0f141e;border:1px solid #1e2736;border-radius:12px;padding:10px 11px;white-space:pre-wrap;word-break:break-word}.note small{display:block;color:#7f8ea3;font-size:11px;margin-top:4px}
""";

    private const string AppJs = """
const $ = s => document.querySelector(s);
const fmt = n => n >= 1073741824 ? (n/1073741824).toFixed(1)+' GB' : n >= 1048576 ? (n/1048576).toFixed(1)+' MB' : n >= 1024 ? (n/1024).toFixed(0)+' KB' : n+' B';
const el = (tag, cls, text) => { const e = document.createElement(tag); if (cls) e.className = cls; if (text != null) e.textContent = text; return e; };
let state = { shelf: [], inbox: [], notes: [] };
async function load() {
  const r = await fetch('./api/state', { cache: 'no-store' });
  if (!r.ok) throw new Error('HTTP '+r.status);
  state = await r.json(); render(); setStatus(true);
}
function setStatus(ok) { const s = $('#status'); s.className = 'indicator ' + (ok ? 'ok' : 'err'); }
function render() {
  const shelf = $('#shelf'); shelf.textContent = '';
  if (!state.shelf.length) shelf.append(el('div','empty','Belum ada file dari komputer.'));
  for (const f of state.shelf) {
    const item = el('div','item'); const link = el('a','', f.name); link.href = './api/download?name=' + encodeURIComponent(f.name);
    const meta = el('small','', fmt(f.size)); link.append(meta); item.append(link);
    const b = el('button','ghost','Unduh'); b.onclick = () => { link.click(); }; item.append(b); shelf.append(item);
  }
  const inbox = $('#inbox'); inbox.textContent = '';
  if (!state.inbox.length) inbox.append(el('div','empty','Belum ada file masuk dari HP.'));
  for (const f of state.inbox) {
    const item = el('div','item'); const left = el('div'); left.append(el('div','', f.name), el('small','', fmt(f.size)));
    const del = el('button','ghost','Hapus'); del.onclick = async () => { await fetch('./api/delete?name=' + encodeURIComponent(f.name), { method:'POST' }); load(); };
    item.append(left, del); inbox.append(item);
  }
  const notes = $('#notes'); notes.textContent = '';
  if (!state.notes.length) notes.append(el('div','empty','Belum ada catatan.'));
  for (const n of state.notes) { const box = el('div','note'); box.append(document.createTextNode(n.text)); const t = el('small','', new Date(n.created*1000).toLocaleString()); box.append(t); notes.append(box); }
}
async function upload(file) {
  const bar = $('#progress'); bar.textContent = ''; const fill = el('i'); bar.append(fill);
  return new Promise((resolve, reject) => {
    const xhr = new XMLHttpRequest();
    xhr.open('POST', './api/upload?name=' + encodeURIComponent(file.name));
    xhr.setRequestHeader('Content-Type', 'application/octet-stream');
    xhr.upload.onprogress = e => { if (e.lengthComputable) fill.style.width = (e.loaded/e.total*100)+'%'; };
    xhr.onload = () => { if (xhr.status >= 200 && xhr.status < 300) resolve(); else reject(new Error('HTTP '+xhr.status)); };
    xhr.onerror = () => reject(new Error('network'));
    xhr.send(file);
  });
}
const input = $('#file');
input.onchange = async () => { for (const f of input.files) { try { await upload(f); } catch(e) { alert('Gagal upload: '+f.name); } } input.value=''; await load(); };
const drop = $('#drop');
drop.ondragover = e => { e.preventDefault(); drop.classList.add('over'); };
drop.ondragleave = () => drop.classList.remove('over');
drop.ondrop = async e => { e.preventDefault(); drop.classList.remove('over'); for (const f of e.dataTransfer.files) { try { await upload(f); } catch(err) { alert('Gagal upload: '+f.name); } } await load(); };
$('#refresh').onclick = () => load().catch(() => setStatus(false));
$('#sendNote').onclick = async () => { const box = $('#note'); const text = box.value.trim(); if (!text) return; const r = await fetch('./api/notes', { method:'POST', headers:{'Content-Type':'text/plain'}, body:text }); if (r.ok) { box.value=''; await load(); } else alert('Gagal kirim catatan'); };
load().catch(() => setStatus(false));
setInterval(() => load().catch(() => setStatus(false)), 5000);
""";
}
