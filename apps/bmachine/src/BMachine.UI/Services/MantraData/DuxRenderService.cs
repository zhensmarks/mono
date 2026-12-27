using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace BMachine.UI.Services.MantraData;

/// <summary>One card request for the DUX-style direct JPG renderer (no Photoshop).</summary>
public sealed class DuxRenderRequest
{
    public string MasterPath { get; init; } = string.Empty;
    public string PhotoPath { get; init; } = string.Empty;
    public Dictionary<string, string> Columns { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> ColumnOrder { get; init; } = new();
    public string OutputDirectory { get; init; } = string.Empty;
    public string BaseName { get; init; } = "card";
    public bool Overwrite { get; init; }
    public bool SavePsd { get; init; } = true;
}

/// <summary>Result of one direct-render invocation.</summary>
public sealed class DuxRenderResult
{
    public bool Ok { get; init; }
    public bool NeedsQc { get; init; }
    public string Status { get; init; } = string.Empty;
    public string Reason { get; init; } = string.Empty;
    public List<string> Files { get; init; } = new();
    public string PsdPath { get; init; } = string.Empty;
    public bool PsdVerified { get; init; }
    public string Error { get; init; } = string.Empty;
    public string RawJson { get; init; } = string.Empty;
}

/// <summary>
/// Runs <c>Scripts/DuxRender/dux_render.py</c> outside the UI thread and returns its JSON result.
/// The helper is a pragmatic port of DUX's direct render pipeline (psd-tools + Pillow): it writes
/// JPG output and a verified layered PSD (DUX raster text/photo layers) without opening Photoshop.
/// A missing Python runtime or helper is surfaced as an error so callers can fall back to Photoshop.
/// </summary>
public sealed class DuxRenderService
{
    private readonly string? _scriptPathOverride;
    private readonly string? _pythonOverride;

    public DuxRenderService(string? scriptPath = null, string? pythonPath = null)
    {
        _scriptPathOverride = scriptPath;
        _pythonOverride = pythonPath;
    }

    public string? ScriptPath => ResolveScriptPath();
    public bool IsAvailable => File.Exists(ScriptPath) && !string.IsNullOrWhiteSpace(ResolvePython());

    public async Task<DuxRenderResult> RenderAsync(
        DuxRenderRequest request,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (request == null) throw new ArgumentNullException(nameof(request));
        var script = ResolveScriptPath();
        if (string.IsNullOrWhiteSpace(script) || !File.Exists(script))
            return Failed($"Direct render helper not found: {script ?? "(null)"}");

        var python = ResolvePython();
        if (string.IsNullOrWhiteSpace(python))
            return Failed("Python is required for direct rendering. Install Python 3 with psd-tools and Pillow.");

        if (string.IsNullOrWhiteSpace(request.MasterPath) || !File.Exists(request.MasterPath))
            return Failed($"Master PSD not found: {request.MasterPath}");
        if (!Directory.Exists(request.OutputDirectory))
            Directory.CreateDirectory(request.OutputDirectory);

        var tempRoot = Path.Combine(Path.GetTempPath(), "bmachine-dux-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);
        var requestPath = Path.Combine(tempRoot, "request.json");
        var resultPath = Path.Combine(tempRoot, "result.json");

        try
        {
            var payload = new Dictionary<string, object?>
            {
                ["master"] = request.MasterPath,
                ["photo"] = request.PhotoPath ?? string.Empty,
                ["columns"] = request.Columns ?? new Dictionary<string, string>(),
                ["column_order"] = request.ColumnOrder ?? new List<string>(),
                ["output_dir"] = request.OutputDirectory,
                ["base_name"] = string.IsNullOrWhiteSpace(request.BaseName) ? "card" : request.BaseName,
                ["options"] = new Dictionary<string, object?>
                {
                    ["overwrite"] = request.Overwrite,
                    ["save_psd"] = request.SavePsd
                }
            };
            await File.WriteAllTextAsync(requestPath, JsonSerializer.Serialize(payload), new UTF8Encoding(false), cancellationToken);

            var psi = new ProcessStartInfo
            {
                FileName = python,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = Path.GetDirectoryName(script) ?? Environment.CurrentDirectory
            };
            if (string.Equals(Path.GetFileNameWithoutExtension(python), "py", StringComparison.OrdinalIgnoreCase))
                psi.ArgumentList.Add("-3");
            psi.ArgumentList.Add(script);
            psi.ArgumentList.Add("--request");
            psi.ArgumentList.Add(requestPath);
            psi.ArgumentList.Add("--result");
            psi.ArgumentList.Add(resultPath);
            psi.Environment["PYTHONIOENCODING"] = "utf-8";
            psi.Environment["PYTHONUTF8"] = "1";

            progress?.Report("Direct render: " + System.IO.Path.GetFileName(request.MasterPath));
            using var process = new Process { StartInfo = psi };
            if (!process.Start())
                return Failed("Could not start Python for direct rendering.");

            var stdoutTask = process.StandardOutput.ReadToEndAsync();
            var stderrTask = process.StandardError.ReadToEndAsync();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromMinutes(5));
            try
            {
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException)
            {
                try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { }
                return Failed("Direct render timed out.");
            }

            var stdout = await stdoutTask;
            var stderr = await stderrTask;
            var raw = File.Exists(resultPath) ? await File.ReadAllTextAsync(resultPath, cancellationToken) : string.Empty;
            return ParseResult(raw, process.ExitCode, stderr, stdout);
        }
        catch (Exception ex)
        {
            return Failed($"Direct render failed: {ex.Message}");
        }
        finally
        {
            try { Directory.Delete(tempRoot, recursive: true); } catch { }
        }
    }

    private static DuxRenderResult ParseResult(string raw, int exitCode, string stderr, string stdout)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            var detail = string.IsNullOrWhiteSpace(stderr) ? stdout : stderr;
            return new DuxRenderResult
            {
                Ok = false,
                Error = $"Direct render produced no result (exit {exitCode}). {detail}".Trim()
            };
        }

        try
        {
            using var doc = JsonDocument.Parse(raw);
            var root = doc.RootElement;
            var ok = root.TryGetProperty("ok", out var okEl) && okEl.ValueKind == JsonValueKind.True;
            var status = GetString(root, "status");
            var reason = GetString(root, "reason");
            var error = GetString(root, "error");
            var files = new List<string>();
            if (root.TryGetProperty("files", out var filesEl) && filesEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in filesEl.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.String)
                    {
                        var file = item.GetString();
                        if (!string.IsNullOrWhiteSpace(file)) files.Add(file);
                    }
                }
            }

            string psdPath = string.Empty;
            bool psdVerified = false;
            if (root.TryGetProperty("psd", out var psdEl) && psdEl.ValueKind == JsonValueKind.Object)
            {
                psdPath = GetString(psdEl, "path");
                psdVerified = psdEl.TryGetProperty("verified", out var verifiedEl) && verifiedEl.ValueKind == JsonValueKind.True;
            }

            return new DuxRenderResult
            {
                Ok = ok && exitCode != 2,
                NeedsQc = ok && exitCode == 3,
                Status = string.IsNullOrWhiteSpace(status) ? (ok ? "OK" : "ERROR") : status,
                Reason = reason,
                Files = files,
                PsdPath = psdPath,
                PsdVerified = psdVerified,
                Error = error,
                RawJson = raw
            };
        }
        catch (Exception ex)
        {
            return new DuxRenderResult
            {
                Ok = false,
                Error = $"Invalid direct render result: {ex.Message}",
                RawJson = raw
            };
        }
    }

    private static string GetString(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var el)) return string.Empty;
        return el.ValueKind switch
        {
            JsonValueKind.String => el.GetString() ?? string.Empty,
            JsonValueKind.Object => el.TryGetProperty("message", out var msg) && msg.ValueKind == JsonValueKind.String
                ? msg.GetString() ?? string.Empty
                : el.ToString(),
            _ => el.ToString()
        };
    }

    private static DuxRenderResult Failed(string error) => new() { Ok = false, Error = error };

    private string? _extractedScriptPath;
    private readonly object _extractLock = new();

    private string? ResolveScriptPath()
    {
        if (!string.IsNullOrWhiteSpace(_scriptPathOverride)) return _scriptPathOverride;

        var candidates = new List<string>();
        var baseDir = AppContext.BaseDirectory;
        candidates.Add(Path.Combine(baseDir, "Scripts", "DuxRender", "dux_render.py"));
        candidates.Add(Path.Combine(Environment.CurrentDirectory, "Scripts", "DuxRender", "dux_render.py"));
        var dir = new DirectoryInfo(baseDir);
        for (int i = 0; i < 8 && dir != null; i++, dir = dir.Parent)
        {
            candidates.Add(Path.Combine(dir.FullName, "Scripts", "DuxRender", "dux_render.py"));
            candidates.Add(Path.Combine(dir.FullName, "apps", "bmachine", "Scripts", "DuxRender", "dux_render.py"));
        }

        var found = candidates.FirstOrDefault(File.Exists);
        if (found != null) return found;

        // Published single-file installs deliver only the exe (manifest components cover
        // exe/Assets/extensions, not Scripts/DuxRender), so keep an embedded copy as fallback.
        return ExtractEmbeddedScript();
    }

    private string? ExtractEmbeddedScript()
    {
        if (!string.IsNullOrWhiteSpace(_extractedScriptPath) && File.Exists(_extractedScriptPath))
            return _extractedScriptPath;

        lock (_extractLock)
        {
            try
            {
                using var stream = typeof(DuxRenderService).Assembly
                    .GetManifestResourceStream("BMachine.UI.dux_render.py");
                if (stream == null) return null;

                var dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "BMachine", "DuxRender");
                Directory.CreateDirectory(dir);
                var path = Path.Combine(dir, "dux_render.py");
                var temp = path + ".tmp-" + Guid.NewGuid().ToString("N");
                using (var output = File.Create(temp))
                {
                    stream.CopyTo(output);
                }
                File.Move(temp, path, overwrite: true);
                _extractedScriptPath = path;
                return path;
            }
            catch
            {
                return null;
            }
        }
    }

    private string? ResolvePython()
    {
        if (!string.IsNullOrWhiteSpace(_pythonOverride))
            return File.Exists(_pythonOverride) ? _pythonOverride : _pythonOverride;

        var env = Environment.GetEnvironmentVariable("BMACHINE_DUX_PYTHON");
        if (!string.IsNullOrWhiteSpace(env) && File.Exists(env)) return env;

        var script = ResolveScriptPath();
        if (!string.IsNullOrWhiteSpace(script))
        {
            var bundled = Path.Combine(Path.GetDirectoryName(script)!, "runtime", "python.exe");
            if (File.Exists(bundled)) return bundled;
        }

        // Prefer the Windows py launcher when available; otherwise python on PATH.
        var pathDirs = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        foreach (var name in new[] { "py.exe", "python.exe" })
        {
            foreach (var dir in pathDirs)
            {
                try
                {
                    var candidate = Path.Combine(dir.Trim(), name);
                    if (File.Exists(candidate)) return candidate;
                }
                catch { }
            }
        }
        return null;
    }
}
