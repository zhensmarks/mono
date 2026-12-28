using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using BMachine.UI.Models;

namespace BMachine.UI.Services;

/// <summary>
/// Mode update lokal (LAN). Alih-alih menembak GitHub, aplikasi membaca
/// <c>manifest.json</c> dari folder update yang dibagi di jaringan (default
/// <c>\\ABENG\mono\updates</c>), lalu menyalin seluruh payload (exe + Scripts\Master +
/// Scripts\Action + Assets) ke folder instalasi lewat helper PowerShell setelah
/// aplikasi ditutup, kemudian membuka ulang aplikasi.
///
/// Format manifest:
/// {
///   "version": "8.4.0",
///   "releasedAt": "2026-10-30T14:00:00+07:00",
///   "notes": ["Checklist Trello auto-refresh", "Tombol refresh di panel checklist"],
///   "payload": "payload"
/// }
/// </summary>
public static class LocalUpdateService
{
    /// <summary>Folder update: server NAS kantor.</summary>
    public const string DefaultFolder = @"\\delapanmataair\Editor\#MASTER DESIGN\SOFTWARE\#PROJECT ROBOT\BMachine";

    /// <summary>Cadangan kalau UNC tidak resolve tapi drive U: sudah dimapping.</summary>
    public const string DriveLetterFolder = @"U:\#MASTER DESIGN\SOFTWARE\#PROJECT ROBOT\BMachine";

    public const string ManifestFileName = "manifest.json";

    /// <summary>
    /// Folder update yang dicoba (urutan: env var override → isian user → NAS UNC → drive U:).
    /// </summary>
    public static IReadOnlyList<string> ResolveCandidates(string? configured)
    {
        var list = new List<string>();

        void Add(string? path)
        {
            var value = (path ?? "").Trim().Trim('"');
            if (string.IsNullOrWhiteSpace(value)) return;
            if (!Path.IsPathRooted(value)) return;
            if (list.Any(p => string.Equals(p, value, StringComparison.OrdinalIgnoreCase))) return;
            list.Add(value);
        }

        Add(Environment.GetEnvironmentVariable("BMACHINE_UPDATE_DIR"));
        Add(configured);
        Add(DefaultFolder);
        Add(DriveLetterFolder);
        return list;
    }

    /// <summary>Folder yang ditampilkan di Settings: env var (opsional) → isian user → folder default.</summary>
    public static string ResolveFolder(string? configured)
    {
        var candidates = ResolveCandidates(configured);
        return candidates.Count > 0 ? candidates[0] : DefaultFolder;
    }


    /// <summary>Riwayat catatan rilis semua versi (opsional; dipakai saat user tertinggal beberapa versi).</summary>
    public const string ChangelogFileName = "changelog.json";

    /// <summary>Batas tunggu baca manifest per kandidat folder.</summary>
    private static readonly TimeSpan ManifestTimeout = TimeSpan.FromSeconds(4);

    public static string GetCurrentVersion()
    {
        var assembly = Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly();
        var version = assembly.GetName().Version;
        return version != null ? $"{version.Major}.{version.Minor}.{version.Build}" : "1.0.0";
    }

    /// <summary>
    /// Baca manifest dari folder update dan bandingkan dengan versi aplikasi.
    /// Tidak pernah melempar exception: kegagalan akses dikembalikan sebagai status.
    /// </summary>
    public static async Task<(UpdateInfo Info, string Status)> CheckAsync(string? folder, bool allowFallback = true)
    {
        var info = new UpdateInfo
        {
            CurrentVersion = GetCurrentVersion(),
            LatestVersion = GetCurrentVersion(),
            IsLocalSource = true
        };

        var errors = new List<string>();

        // Coba berurutan: env var → setting user → folder default (UNC) → drive U:.
        var candidates = allowFallback
            ? ResolveCandidates(folder)
            : new[] { ResolveFolder(folder) };

        foreach (var candidate in candidates)
        {
            UpdateInfo? manifest = null;
            string error = "";

            var readTask = Task.Run(() =>
            {
                var ok = TryReadManifest(candidate, out var parsed, out var parseError);
                manifest = parsed;
                error = parseError;
                return ok;
            });

            var finished = await Task.WhenAny(readTask, Task.Delay(ManifestTimeout)) == readTask;

            if (!finished)
            {
                errors.Add(LocalizationRuntime.Current?.FormatWithFallback("dashboardmsg.update.folderTimeout", "Update folder did not respond: {0}", candidate) ?? $"Update folder did not respond: {candidate}");
                continue;
            }

            if (!readTask.Result || manifest == null)
            {
                if (!string.IsNullOrWhiteSpace(error)) errors.Add(error);
                continue;
            }

            var parsedManifest = manifest;
            info.SourceFolder = candidate;
            info.LatestVersion = parsedManifest.LatestVersion;
            info.Notes = parsedManifest.Notes;
            info.Changelog = parsedManifest.Changelog;
            info.ReleaseNotes = parsedManifest.ReleaseNotes;
            info.PayloadFolder = parsedManifest.PayloadFolder;
            info.DownloadUrl = parsedManifest.PayloadFolder;
            info.Sha256 = parsedManifest.Sha256;
            info.SizeBytes = parsedManifest.SizeBytes;

            var current = ParseVersion(info.CurrentVersion);
            var latest = ParseVersion(parsedManifest.LatestVersion);

            if (latest != null && current != null)
            {
                info.IsUpdateAvailable = latest > current;
            }
            else
            {
                info.IsUpdateAvailable = !string.Equals(
                    parsedManifest.LatestVersion.TrimStart('v', 'V'),
                    info.CurrentVersion,
                    StringComparison.OrdinalIgnoreCase);
            }

            // Update yang isinya sudah masuk lewat jalur tanpa-restart tidak perlu ditawarkan lagi
            // sampai aplikasi dibuka ulang (versi exe-nya memang belum berubah).
            var appliedHot = ReadAppliedHotVersion();
            if (info.IsUpdateAvailable && appliedHot != null &&
                string.Equals(appliedHot,
                    parsedManifest.LatestVersion.TrimStart('v', 'V'),
                    StringComparison.OrdinalIgnoreCase))
            {
                info.IsUpdateAvailable = false;
                info.AlreadyAppliedWithoutRestart = true;
            }

            var status = info.AlreadyAppliedWithoutRestart
                ? (LocalizationRuntime.Current?.FormatWithFallback("dashboardmsg.update.appliedWithoutRestart", "v{0}: the script update was applied without restarting (the new app version will be installed after reopening the app).", info.CurrentVersion) ?? $"v{info.CurrentVersion}: the script update was applied without restarting (the new app version will be installed after reopening the app).")
                : info.IsUpdateAvailable
                    ? (LocalizationRuntime.Current?.FormatWithFallback("dashboardmsg.update.available", "New version v{0} is available.", parsedManifest.LatestVersion) ?? $"New version v{parsedManifest.LatestVersion} is available.")
                    : (LocalizationRuntime.Current?.FormatWithFallback("dashboardmsg.update.upToDate", "Already up to date (v{0}).", info.CurrentVersion) ?? $"Already up to date (v{info.CurrentVersion}).");

            return (info, status);
        }

        info.SourceFolder = ResolveFolder(folder);
        var detail = errors.Count > 0 ? string.Join(" | ", errors) : (LocalizationRuntime.Current?.GetString("dashboardmsg.update.manifestNotFound", "manifest.json was not found") ?? "manifest.json was not found");
        return (info, LocalizationRuntime.Current?.FormatWithFallback("dashboardmsg.update.folderUnreadable", "Update folder cannot be read ({0})", detail) ?? $"Update folder cannot be read ({detail})");
    }

    private static bool TryReadManifest(string folder, out UpdateInfo? info, out string error)
    {
        info = null;
        error = "";

        try
        {
            var path = Path.Combine(folder, ManifestFileName);
            if (!File.Exists(path))
            {
                error = LocalizationRuntime.Current?.FormatWithFallback("dashboardmsg.update.manifestNotFoundAt", "manifest.json was not found in {0}", folder) ?? $"manifest.json was not found in {folder}";
                return false;
            }

            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            var root = doc.RootElement;

            if (!root.TryGetProperty("version", out var versionEl) || versionEl.ValueKind != JsonValueKind.String)
            {
                error = LocalizationRuntime.Current?.GetString("dashboardmsg.update.manifestMissingVersion", "manifest.json is missing the 'version' field.") ?? "manifest.json is missing the 'version' field.";
                return false;
            }

            var payloadName = root.TryGetProperty("payload", out var payloadEl) && payloadEl.ValueKind == JsonValueKind.String
                ? payloadEl.GetString() ?? "payload"
                : "payload";

            var result = new UpdateInfo
            {
                IsLocalSource = true,
                SourceFolder = folder,
                LatestVersion = (versionEl.GetString() ?? "").Trim().TrimStart('v', 'V'),
                PayloadFolder = Path.Combine(folder, payloadName),
                Sha256 = root.TryGetProperty("sha256", out var shaEl) && shaEl.ValueKind == JsonValueKind.String
                    ? (shaEl.GetString() ?? "").Trim()
                    : ""
            };

            result.Notes = ReadNotes(root);

            if (root.TryGetProperty("sizeBytes", out var sizeEl) && sizeEl.ValueKind == JsonValueKind.Number)
            {
                result.SizeBytes = sizeEl.TryGetInt64(out var size) ? size : 0;
            }

            // Komponen update (opsional). Manifest lama tanpa field ini = Components kosong
            // → helper menjalankan update apa adanya (perilaku lama).
            result.Components = ReadComponents(root);

            // Changelog versi yang belum dipasang (opsional): dipakai dialog update untuk
            // menggabungkan catatan rilis kalau user tertinggal beberapa versi.
            result.Changelog = ReadChangelog(folder, result.LatestVersion);

            info = result;
            return true;
        }
        catch (Exception ex)
        {
            error = LocalizationRuntime.Current?.FormatWithFallback("dashboardmsg.update.manifestReadFailed", "Failed to read manifest: {0}", ex.Message) ?? $"Failed to read manifest: {ex.Message}";
            return false;
        }
    }

    /// <summary>Baca array/string "notes" jadi daftar poin (dipakai manifest maupun changelog).</summary>
    private static List<string> ReadNotes(JsonElement parent)
    {
        var notes = new List<string>();
        if (!parent.TryGetProperty("notes", out var notesEl)) return notes;

        if (notesEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var note in notesEl.EnumerateArray())
            {
                if (note.ValueKind != JsonValueKind.String) continue;
                var text = (note.GetString() ?? "").Trim();
                if (!string.IsNullOrEmpty(text)) notes.Add(text);
            }
        }
        else if (notesEl.ValueKind == JsonValueKind.String)
        {
            foreach (var line in (notesEl.GetString() ?? "").Split('\n'))
            {
                var text = line.Trim().TrimStart('-', '*', '•').Trim();
                if (!string.IsNullOrEmpty(text)) notes.Add(text);
            }
        }

        return notes;
    }

    /// <summary>
    /// Baca changelog.json (opsional) dan ambil versi yang LEBIH BARU dari versi app tapi
    /// tidak melewati versi manifest (payloadnya belum ada). Urut naik: versi terlama dulu,
    /// supaya dialog update bisa menampilkan "------- vX -------" dari yang paling lama.
    /// Folder tanpa changelog.json atau file rusak = daftar kosong (pakai notes manifest).
    /// </summary>
    private static List<UpdateChangelogSection> ReadChangelog(string folder, string latestVersion)
    {
        var sections = new List<UpdateChangelogSection>();

        try
        {
            var path = Path.Combine(folder, ChangelogFileName);
            if (!File.Exists(path)) return sections;

            var current = ParseVersion(GetCurrentVersion());
            var latest = ParseVersion(latestVersion);

            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return sections;

            foreach (var entry in doc.RootElement.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.Object) continue;

                var versionText = entry.TryGetProperty("version", out var versionEl) &&
                                  versionEl.ValueKind == JsonValueKind.String
                    ? (versionEl.GetString() ?? "").Trim().TrimStart('v', 'V')
                    : "";
                var parsed = ParseVersion(versionText);
                if (parsed == null) continue;
                if (current != null && parsed <= current) continue;   // sudah dipasang user
                if (latest != null && parsed > latest) continue;      // belum ada payload-nya

                var notes = ReadNotes(entry);
                if (notes.Count == 0) continue;

                sections.Add(new UpdateChangelogSection { Version = versionText, Notes = notes });
            }

            sections.Sort((a, b) =>
            {
                var va = ParseVersion(a.Version);
                var vb = ParseVersion(b.Version);
                if (va == null || vb == null) return string.CompareOrdinal(a.Version, b.Version);
                return va.CompareTo(vb);
            });
        }
        catch { /* changelog opsional: rusak/tidak terbaca = pakai catatan manifest */ }

        return sections;
    }

    private static List<ManifestComponentInfo> ReadComponents(JsonElement root)
    {
        var list = new List<ManifestComponentInfo>();
        if (!root.TryGetProperty("components", out var compEl) || compEl.ValueKind != JsonValueKind.Array)
            return list;

        foreach (var el in compEl.EnumerateArray())
        {
            if (el.ValueKind != JsonValueKind.Object) continue;
            var comp = new ManifestComponentInfo();
            if (el.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String) comp.Name = n.GetString() ?? "";
            if (el.TryGetProperty("changed", out var c) && c.ValueKind == JsonValueKind.True) comp.Changed = true;
            if (el.TryGetProperty("included", out var i) && i.ValueKind == JsonValueKind.False) comp.Included = false;
            if (el.TryGetProperty("paths", out var p) && p.ValueKind == JsonValueKind.Array)
            {
                foreach (var pathEl in p.EnumerateArray())
                    if (pathEl.ValueKind == JsonValueKind.String)
                    {
                        var v = pathEl.GetString();
                        if (!string.IsNullOrWhiteSpace(v)) comp.Paths.Add(v);
                    }
            }
            if (!string.IsNullOrWhiteSpace(comp.Name)) list.Add(comp);
        }
        return list;
    }

    private static Version? ParseVersion(string value)
    {
        var clean = (value ?? "").Trim().TrimStart('v', 'V');
        return Version.TryParse(clean, out var parsed) ? parsed : null;
    }

    /// <summary>Hasil penyiapan update. <c>RestartRequired</c> = aplikasi harus ditutup dulu.</summary>
    public sealed record ApplyResult(bool Ok, string Message, bool RestartRequired);

    /// <summary>
    /// Versi yang sudah diterapkan lewat update tanpa restart. Aplikasi masih berjalan dengan
    /// versi lama, jadi tanpa penanda ini banner/notif update akan terus muncul walaupun isinya
    /// sudah masuk. Bisa diarahkan ke file lain saat pengujian.
    /// </summary>
    internal static string AppliedHotVersionFile { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "BMachine", "applied_hot_version.txt");

    internal static string? ReadAppliedHotVersion()
    {
        try
        {
            return File.Exists(AppliedHotVersionFile)
                ? File.ReadAllText(AppliedHotVersionFile).Trim().TrimStart('v', 'V')
                : null;
        }
        catch { return null; }
    }

    internal static void SaveAppliedHotVersion(string? version)
    {
        try
        {
            var v = (version ?? "").Trim().TrimStart('v', 'V');
            if (v.Length == 0) return;
            var dir = Path.GetDirectoryName(AppliedHotVersionFile);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(AppliedHotVersionFile, v, new UTF8Encoding(false));
        }
        catch { }
    }

    /// <summary>
    /// Perlu restart atau tidak. Restart WAJIB kalau:
    /// - komponen Aplikasi ikut dipilih dan ada file-nya yang berbeda (exe / Assets), atau
    /// - ada file skrip BARU atau HILANG pada komponen skrip yang dipilih (daftar tombol
    ///   dibangun saat aplikasi start, jadi penambahan/penghapusan file baru terlihat
    ///   setelah restart).
    /// Kalau hanya ISI file skrip yang berubah (mis. satu .jsx), cukup copy di tempat:
    /// JSX dibaca Photoshop tiap tombol ditekan, jadi langsung berlaku tanpa restart.
    /// </summary>
    internal static (bool NeedRestart, string Reason) EvaluateRestart(
        UpdateInfo info, IEnumerable<string>? selectedComponents, string installDir)
    {
        var comps = (info?.Components ?? new List<BMachine.UI.Models.ManifestComponentInfo>())
            .Where(c => c != null && c.Files is { Count: > 0 }).ToList();
        if (comps.Count == 0) return (true, "Manifest lama tanpa daftar file: pakai jalur salin penuh.");

        var selected = selectedComponents?.Where(s => !string.IsNullOrWhiteSpace(s)).ToList() ?? new List<string>();
        bool allSelected = selected.Count == 0;
        var chosen = comps.Where(c => allSelected || selected.Contains(c.Name, StringComparer.OrdinalIgnoreCase)).ToList();

        foreach (var comp in chosen)
        {
            bool isApp = string.Equals(comp.Name, "Aplikasi", StringComparison.OrdinalIgnoreCase);

            foreach (var rel in comp.Files!.Keys)
            {
                var target = Path.Combine(installDir, rel.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(target))
                {
                    if (isApp) return (true, "EXE/Assets belum lengkap di folder instalasi.");
                    return (true, $"Ada file skrip baru ({rel}); daftar tombol dibangun saat start.");
                }

                if (isApp)
                {
                    try
                    {
                        var have = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(target)));
                        if (!string.Equals(have, comp.Files[rel], StringComparison.OrdinalIgnoreCase))
                            return (true, "Program (exe/Assets) berubah.");
                    }
                    catch { return (true, "Gagal memeriksa file program."); }
                }
            }

            // File yang ADA di install tapi tidak ada lagi di payload = dihapus di versi baru.
            if (!isApp && comp.Paths is { Count: > 0 })
            {
                var wanted = new HashSet<string>(comp.Files.Keys.Select(k => k.Replace('\\', '/')),
                    StringComparer.OrdinalIgnoreCase);
                foreach (var p in comp.Paths)
                {
                    var dir = Path.Combine(installDir, p.Replace('\\', '/').Replace('/', Path.DirectorySeparatorChar));
                    if (!Directory.Exists(dir)) continue;
                    foreach (var file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
                    {
                        var rel = Path.GetRelativePath(installDir, file).Replace('\\', '/');
                        if (!wanted.Contains(rel)) return (true, $"Ada file skrip yang dihapus ({rel}).");
                    }
                }
            }
        }

        return (false, "Hanya isi file skrip yang berubah: cukup disalin tanpa menutup aplikasi.");
    }

    /// <summary>
    /// Terapkan update: tulis helper PowerShell yang menyalin payload ke folder instalasi.
    /// Kalau <c>RestartRequired</c> true, helper menunggu proses ini keluar lalu membuka
    /// aplikasi lagi; kalau false, file disalin saat aplikasi tetap jalan (JSX terpakai
    /// langsung karena dibaca tiap tombol ditekan).
    /// Parameter <c>selectedComponents</c> = nama komponen yang dipilih user; kosong = semua.
    /// </summary>
    public static async Task<ApplyResult> ApplyAsync(UpdateInfo info, IEnumerable<string>? selectedComponents = null)
    {
        if (info == null || !info.IsLocalSource || string.IsNullOrWhiteSpace(info.PayloadFolder))
            return new ApplyResult(false, "Sumber update tidak valid.", false);

        var payload = info.PayloadFolder;
        if (!Directory.Exists(payload))
            return new ApplyResult(false, $"Folder payload tidak ditemukan: {payload}", false);

        var payloadExe = Path.Combine(payload, "BMachine.App.exe");
        if (!File.Exists(payloadExe))
            return new ApplyResult(false, "Payload tidak berisi BMachine.App.exe.", false);

        // Verifikasi isi payload: kalau hash tidak cocok dengan manifest, update dibatalkan.
        // Ini yang bikin folder update aman walau ada yang mencoba menaruh exe lain.
        if (!string.IsNullOrWhiteSpace(info.Sha256))
        {
            var actual = await ComputeSha256Async(payloadExe);
            if (!string.Equals(actual, info.Sha256, StringComparison.OrdinalIgnoreCase))
                return new ApplyResult(false, "Payload tidak cocok dengan manifest (SHA256 beda). Update dibatalkan.", false);
        }

        var installDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
        var (needRestart, _) = EvaluateRestart(info, selectedComponents, installDir);
        var script = BuildApplyScript(payload, installDir, Environment.ProcessId, selectedComponents, info.Components, needRestart);
        var scriptPath = Path.Combine(Path.GetTempPath(), $"bmachine-update-{Guid.NewGuid():N}.ps1");

        try
        {
            await File.WriteAllTextAsync(scriptPath, script, new UTF8Encoding(false));

            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{scriptPath}\"",
                UseShellExecute = false,
                CreateNoWindow = true
            };

            if (!needRestart) SaveAppliedHotVersion(info.LatestVersion);

            Process.Start(psi);
            var message = needRestart
                ? "Pembaruan siap. Aplikasi akan ditutup lalu dibuka kembali."
                : "Update skrip diterapkan tanpa menutup aplikasi (langsung berlaku saat tombol dipakai).";
            return new ApplyResult(true, message, needRestart);
        }
        catch (Exception ex)
        {
            return new ApplyResult(false, $"Gagal menyiapkan update: {ex.Message}", false);
        }
    }

    private static async Task<string> ComputeSha256Async(string path)
    {
        await using var stream = File.OpenRead(path);
        using var sha = System.Security.Cryptography.SHA256.Create();
        var hash = await sha.ComputeHashAsync(stream);
        return Convert.ToHexString(hash);
    }

    internal static string BuildApplyScript(
        string payload,
        string installDir,
        int processId,
        IEnumerable<string>? selectedComponents,
        List<BMachine.UI.Models.ManifestComponentInfo> manifestComponents,
        bool restartApp = true)
    {
        static string Q(string value) => "'" + (value ?? "").Replace("'", "''") + "'";

        var log = Path.Combine(Path.GetTempPath(), "bmachine-update.log");

        // Filter komponen: kalau user memilih subset, hanya salin komponen itu.
        // Kalau manifest tidak punya field components, salin semua (perilaku lama).
        var comps = (manifestComponents ?? new List<BMachine.UI.Models.ManifestComponentInfo>())
            .Where(c => c != null).ToList();
        bool hasFileMaps = comps.Any(c => c.Files is { Count: > 0 });
        var selectedNames = selectedComponents?.Where(s => !string.IsNullOrWhiteSpace(s)).ToList()
                            ?? new List<string>();

        // Tanpa pilihan eksplisit (jalur lama: ApplyAsync dipanggil tanpa daftar komponen),
        // perlakukan seperti mode lama — semua komponen ikut — tapi tetap per-file supaya
        // update kecil tidak menimpa seluruh folder.
        if (hasFileMaps && selectedNames.Count == 0)
        {
            selectedNames = comps.Select(c => c.Name).ToList();
        }

        bool useFilter = comps.Count > 0 && selectedNames.Count > 0;

        string filterBlock;
        if (useFilter)
        {
            var json = System.Text.Json.JsonSerializer.Serialize(new
            {
                selected = selectedNames,
                components = comps.Select(c => new { name = c.Name, changed = c.Changed, included = c.Included, paths = c.Paths, atomic = c.Atomic, files = c.Files })
            });
            filterBlock =
                "$componentsJson = " + Q(json) + "\n" +
                "$components = ($componentsJson | ConvertFrom-Json).components\n" +
                "$selectedSet = @(($componentsJson | ConvertFrom-Json).selected)\n" +
                "function Get-SelectedComp([string]$name) {\n" +
                "    $c = $components | Where-Object { $_.name -eq $name } | Select-Object -First 1\n" +
                "    if ($c -and $selectedSet -contains $c.name) { return $c }\n" +
                "    return $null\n" +
                "}\n";
        }
        else filterBlock = "$componentsJson = $null\n";

        var sb = new System.Text.StringBuilder();
        sb.Append("$ErrorActionPreference = 'Continue'\n");
        sb.Append($"$log = {Q(log)}\n");
        sb.Append("function Write-Log([string]$m) {\n");
        sb.Append("    try { Add-Content -LiteralPath $log -Value ('[{0}] {1}' -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), $m) } catch { }\n");
        sb.Append("}\n\n");
        sb.Append($"$install = {Q(installDir)}\n");
        sb.Append($"$payload = {Q(payload)}\n");
        sb.Append("$exe     = Join-Path $install 'BMachine.App.exe'\n\n");
        sb.Append(filterBlock);
        sb.Append("\n");

        sb.Append("Write-Log '--- mulai update ---'\n");
        if (restartApp)
        {
            // Tunggu aplikasi lama benar-benar keluar sebelum menimpa file program.
            sb.Append($"try {{ Wait-Process -Id {processId} -Timeout 180 -ErrorAction SilentlyContinue }} catch {{ }}\n");
        }
        else
        {
            sb.Append("Write-Log 'update tanpa restart: aplikasi tetap jalan'\n");
        }
        sb.Append("Start-Sleep -Milliseconds 800\n\n");

        // === MODE PER-FILE: manifest membawa daftar file + hash ===
        // Hanya file yang benar-benar berbeda yang disalin. Komponen atomic (Scripts\Master)
        // disalin utuh kalau ada satu file yang berubah, supaya isi folder tetap satu kesatuan.
        sb.Append("$hasFiles = $false\n");
        sb.Append("if ($components) { foreach ($c in $components) { if ($c.files) { $hasFiles = $true } } }\n");
        sb.Append("if ($hasFiles) {\n");
        sb.Append("    $selNames = @($components | Where-Object { $selectedSet -contains $_.name } | ForEach-Object { $_.name })\n");
        sb.Append("    $appSelected = ($selNames -contains 'Aplikasi')\n");
        sb.Append("    if ($appSelected -and (Test-Path -LiteralPath $exe)) {\n");
        sb.Append("        try { Copy-Item -LiteralPath $exe -Destination ($exe + '.bak') -Force } catch { Write-Log ('backup gagal: ' + $_.Exception.Message) }\n");
        sb.Append("    }\n");
        sb.Append("    if ($appSelected) {\n");
        sb.Append("        $removeList = Join-Path $payload 'remove-on-update.txt'\n");
        sb.Append("        if (Test-Path -LiteralPath $removeList) {\n");
        sb.Append("            foreach ($rel in (Get-Content -LiteralPath $removeList)) {\n");
        sb.Append("                $rel = $rel.Trim()\n");
        sb.Append("                if ($rel -eq '' -or $rel.StartsWith('#')) { continue }\n");
        sb.Append("                $t = [IO.Path]::Combine($install, $rel.Replace('/', [IO.Path]::DirectorySeparatorChar))\n");
        sb.Append("                if (Test-Path -LiteralPath $t) {\n");
        sb.Append("                    try { Remove-Item -LiteralPath $t -Force -ErrorAction Stop; Write-Log ('dihapus: ' + $rel) }\n");
        sb.Append("                    catch { Write-Log ('gagal hapus ' + $rel + ': ' + $_.Exception.Message) }\n");
        sb.Append("                }\n");
        sb.Append("            }\n");
        sb.Append("        }\n");
        sb.Append("    }\n");
        sb.Append("    function Copy-One([string]$rel) {\n");
        sb.Append("        $dst = [IO.Path]::Combine($install, ($rel -replace '/', [IO.Path]::DirectorySeparatorChar))\n");
        sb.Append("        $dir = [IO.Path]::GetDirectoryName($dst)\n");
        sb.Append("        if ($dir -and -not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }\n");
        sb.Append("        Copy-Item -LiteralPath (Join-Path $payload ($rel -replace '/', [IO.Path]::DirectorySeparatorChar)) -Destination $dst -Force\n");
        sb.Append("    }\n");
        sb.Append("    function Get-InstalledHash([string]$rel) {\n");
        sb.Append("        $dst = [IO.Path]::Combine($install, ($rel -replace '/', [IO.Path]::DirectorySeparatorChar))\n");
        sb.Append("        if (-not (Test-Path -LiteralPath $dst)) { return '' }\n");
        sb.Append("        try { return (Get-FileHash -LiteralPath $dst -Algorithm SHA256).Hash } catch { return '' }\n");
        sb.Append("    }\n");
        sb.Append("    try {\n");
        sb.Append("        foreach ($comp in $components) {\n");
        sb.Append("            if (-not ($selNames -contains $comp.name)) { Write-Log ('komponen ' + $comp.name + ' dilewati (tidak dipilih)'); continue }\n");
        sb.Append("            if (-not $comp.files) { Write-Log ('komponen ' + $comp.name + ': manifest tanpa daftar file, dilewati'); continue }\n");
        sb.Append("            $props = @($comp.files.PSObject.Properties)\n");
        sb.Append("            $copyAll = $false\n");
        sb.Append("            if ($comp.atomic) {\n");
        sb.Append("                foreach ($p in $props) { if ((Get-InstalledHash $p.Name) -ne $p.Value) { $copyAll = $true; break } }\n");
        sb.Append("                if (-not $copyAll) { Write-Log ('komponen ' + $comp.name + ' sudah sama, dilewati'); continue }\n");
        sb.Append("            }\n");
        sb.Append("            $n = 0\n");
        sb.Append("            foreach ($p in $props) {\n");
        sb.Append("                if (-not $copyAll -and (Get-InstalledHash $p.Name) -eq $p.Value) { continue }\n");
        sb.Append("                Copy-One $p.Name; $n++\n");
        sb.Append("            }\n");
        sb.Append("            Write-Log ('komponen ' + $comp.name + ': ' + $n + ' dari ' + $props.Count + ' file disalin')\n");
        sb.Append("        }\n");
        sb.Append("        if (Test-Path -LiteralPath ($exe + '.bak')) { try { Remove-Item -LiteralPath ($exe + '.bak') -Force } catch { } }\n");
        sb.Append("    } catch {\n");
        sb.Append("        Write-Log ('gagal update: ' + $_.Exception.Message)\n");
        sb.Append("        if (Test-Path -LiteralPath ($exe + '.bak')) { try { Copy-Item -LiteralPath ($exe + '.bak') -Destination $exe -Force; Write-Log 'exe lama dipulihkan' } catch { } }\n");
        sb.Append("    }\n");
        sb.Append("} else {\n");


        // Komponen APLIKASI
        sb.Append("# === Komponen APLIKASI (BMachine.App.exe + Assets) ===\n");
        sb.Append("$appComp = Get-SelectedComp 'Aplikasi'\n");
        sb.Append("$copyApp = if ($componentsJson) { $appComp -ne $null } else { $true }\n");
        sb.Append("if ($copyApp) {\n");
        sb.Append("    if (Test-Path -LiteralPath $exe) {\n");
        sb.Append("        try { Copy-Item -LiteralPath $exe -Destination ($exe + '.bak') -Force } catch { Write-Log ('backup gagal: ' + $_.Exception.Message) }\n");
        sb.Append("    }\n");
        sb.Append("    $removeList = Join-Path $payload 'remove-on-update.txt'\n");
        sb.Append("    if (Test-Path -LiteralPath $removeList) {\n");
        sb.Append("        foreach ($rel in (Get-Content -LiteralPath $removeList)) {\n");
        sb.Append("            $rel = $rel.Trim()\n");
        sb.Append("            if ($rel -eq '' -or $rel.StartsWith('#')) { continue }\n");
        sb.Append("            $target = [IO.Path]::Combine($install, $rel.Replace('/', [IO.Path]::DirectorySeparatorChar))\n");
        sb.Append("            if (Test-Path -LiteralPath $target) {\n");
        sb.Append("                try { Remove-Item -LiteralPath $target -Force -ErrorAction Stop; Write-Log ('dihapus: ' + $rel) }\n");
        sb.Append("                catch { Write-Log ('gagal hapus ' + $rel + ': ' + $_.Exception.Message) }\n");
        sb.Append("            }\n");
        sb.Append("        }\n");
        sb.Append("    }\n");
        sb.Append("    try {\n");
        sb.Append("        Copy-Item -Path (Join-Path $payload 'BMachine.App.exe') -Destination $install -Force\n");
        sb.Append("        $assetsDir = Join-Path $payload 'Assets'\n");
        sb.Append("        if (Test-Path $assetsDir) {\n");
        sb.Append("            Copy-Item -Path $assetsDir -Destination (Join-Path $install 'Assets') -Recurse -Force\n");
        sb.Append("        }\n");
        sb.Append("        Write-Log 'komponen Aplikasi tersalin'\n");
        sb.Append("    } catch { Write-Log ('gagal salin Aplikasi: ' + $_.Exception.Message) }\n");
        sb.Append("} else { Write-Log 'komponen Aplikasi dilewati (user tidak pilih; file lama di-skip, tidak dihapus)'; if (Test-Path -LiteralPath $exe) { try { Remove-Item -LiteralPath ($exe + '.bak') -Force -ErrorAction SilentlyContinue } catch { } } }\n\n");

        // Komponen MASTER
        sb.Append("# === Komponen MASTER (Scripts\\Master) ===\n");
        sb.Append("$masterComp = Get-SelectedComp 'Master'\n");
        sb.Append("$copyMaster = if ($componentsJson) { $masterComp -ne $null } else { $true }\n");
        sb.Append("if ($copyMaster) {\n");
        sb.Append("    $masterDir = Join-Path $payload 'Scripts\\Master'\n");
        sb.Append("    if (Test-Path $masterDir) {\n");
        sb.Append("        $masterDst = Join-Path $install 'Scripts\\Master'\n");
        sb.Append("        if (-not (Test-Path $masterDst)) { New-Item -ItemType Directory -Path $masterDst -Force | Out-Null }\n");
        sb.Append("        try {\n");
        sb.Append("            Get-ChildItem -Path $masterDir -Recurse -Force | ForEach-Object {\n");
        sb.Append("                $rel = $_.FullName.Substring($masterDir.Length).TrimStart('\\')\n");
        sb.Append("                $target = Join-Path $masterDst $rel\n");
        sb.Append("                if ($_.PSIsContainer) {\n");
        sb.Append("                    if (-not (Test-Path $target)) { New-Item -ItemType Directory -Path $target -Force | Out-Null }\n");
        sb.Append("                } else {\n");
        sb.Append("                    if (-not (Test-Path (Split-Path $target))) { New-Item -ItemType Directory -Path (Split-Path $target) -Force | Out-Null }\n");
        sb.Append("                    Copy-Item -LiteralPath $_.FullName -Destination $target -Force\n");
        sb.Append("                }\n");
        sb.Append("            }\n");
        sb.Append("            Write-Log 'komponen Master tersalin'\n");
        sb.Append("        } catch { Write-Log ('gagal salin Master: ' + $_.Exception.Message) }\n");
        sb.Append("    }\n");
        sb.Append("} else { Write-Log 'komponen Master dilewati (user tidak pilih; modifikasi user aman, folder lama tetap)' }\n\n");

        // Komponen ACTION
        sb.Append("# === Komponen ACTION (Scripts\\Action) ===\n");
        sb.Append("$actionComp = Get-SelectedComp 'Action'\n");
        sb.Append("$copyAction = if ($componentsJson) { $actionComp -ne $null } else { $true }\n");
        sb.Append("if ($copyAction) {\n");
        sb.Append("    $actionDir = Join-Path $payload 'Scripts\\Action'\n");
        sb.Append("    if (Test-Path $actionDir) {\n");
        sb.Append("        $actionDst = Join-Path $install 'Scripts\\Action'\n");
        sb.Append("        if (-not (Test-Path $actionDst)) { New-Item -ItemType Directory -Path $actionDst -Force | Out-Null }\n");
        sb.Append("        try {\n");
        sb.Append("            Get-ChildItem -Path $actionDir -Recurse -Force | ForEach-Object {\n");
        sb.Append("                $rel = $_.FullName.Substring($actionDir.Length).TrimStart('\\')\n");
        sb.Append("                $target = Join-Path $actionDst $rel\n");
        sb.Append("                if ($_.PSIsContainer) {\n");
        sb.Append("                    if (-not (Test-Path $target)) { New-Item -ItemType Directory -Path $target -Force | Out-Null }\n");
        sb.Append("                } else {\n");
        sb.Append("                    if (-not (Test-Path (Split-Path $target))) { New-Item -ItemType Directory -Path (Split-Path $target) -Force | Out-Null }\n");
        sb.Append("                    Copy-Item -LiteralPath $_.FullName -Destination $target -Force\n");
        sb.Append("                }\n");
        sb.Append("            }\n");
        sb.Append("            Write-Log 'komponen Action tersalin'\n");
        sb.Append("        } catch { Write-Log ('gagal salin Action: ' + $_.Exception.Message) }\n");
        sb.Append("    }\n");
        sb.Append("} else { Write-Log 'komponen Action dilewati (user tidak pilih; modifikasi user aman, folder lama tetap)' }\n\n");
        sb.Append("}\n\n");   // tutup cabang fallback (manifest lama)

        // Perilaku lama: salin payload apa adanya
        sb.Append("if (-not $componentsJson) {\n");
        sb.Append("    # Mode lama: tanpa filter komponen, salin seluruh payload\n");
        sb.Append("    try {\n");
        sb.Append("        Copy-Item -Path (Join-Path $payload '*') -Destination $install -Force\n");
        sb.Append("        Write-Log 'payload tersalin (mode lama)'\n");
        sb.Append("    } catch {\n");
        sb.Append("        if (Test-Path -LiteralPath ($exe + '.bak')) {\n");
        sb.Append("            try { Copy-Item -LiteralPath ($exe + '.bak') -Destination $exe -Force; Write-Log 'exe lama dipulihkan' } catch { }\n");
        sb.Append("        }\n");
        sb.Append("    }\n");
        sb.Append("}\n\n");

        if (restartApp)
        {
            sb.Append("Write-Log 'membuka aplikasi'\n");
            sb.Append("Start-Process -FilePath $exe\n");
        }
        else
        {
            sb.Append("Write-Log 'selesai tanpa restart'\n");
        }

        sb.Append("Remove-Item -LiteralPath $MyInvocation.MyCommand.Path -Force -ErrorAction SilentlyContinue\n");

        return sb.ToString();
    }
}
