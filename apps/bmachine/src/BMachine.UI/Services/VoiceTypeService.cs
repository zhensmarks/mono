using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace BMachine.UI.Services;

/// <summary>
/// Voice Type lokal (port win_voice.rs Luna Land): rekam mikrofon lewat MCI waveaudio
/// (16 kHz mono 16-bit WAV), transkripsi dengan whisper-cli out-of-process, tanpa memuat
/// bobot AI ke proses BMachine. Engine + model diunduh hanya saat user menekan Install.
/// </summary>
public static class VoiceTypeService
{
    public const string WhisperBinUrl = "https://github.com/ggml-org/whisper.cpp/releases/download/b5907/whisper-bin-x64.zip";
    public const string WhisperModelTinyUrl = "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-tiny.bin";
    private const string McAlias = "bmvoice";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(10) };
    private static string? _recordingPath;
    private static bool _recording;
    private static readonly object Gate = new();

    public static string VoiceDirectory
    {
        get
        {
            var root = LyricSyncStore.DataDirectoryOverride;
            if (!string.IsNullOrWhiteSpace(root)) return Path.Combine(root, "voice");
            try { root = BMachine.Core.Platform.PlatformServiceFactory.Get().GetAppDataDirectory(); }
            catch { root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BMachine"); }
            return Path.Combine(root, "voice");
        }
    }

    public static string? WhisperCliPath
    {
        get
        {
            var dir = VoiceDirectory;
            foreach (var candidate in new[]
                     {
                         Path.Combine(dir, "whisper-cli.exe"),
                         Path.Combine(dir, "Release", "whisper-cli.exe"),
                         Path.Combine(dir, "bin", "whisper-cli.exe"),
                         Path.Combine(dir, "main.exe")
                     })
                if (File.Exists(candidate)) return candidate;
            try
            {
                foreach (var sub in Directory.EnumerateDirectories(dir))
                {
                    var c = Path.Combine(sub, "whisper-cli.exe");
                    if (File.Exists(c)) return c;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            return null;
        }
    }

    public static string? WhisperModelPath
    {
        get
        {
            var dir = VoiceDirectory;
            foreach (var name in new[] { "ggml-base.bin", "ggml-tiny.bin", "ggml-small.bin" })
            {
                var path = Path.Combine(dir, name);
                if (File.Exists(path) && new FileInfo(path).Length > 20 * 1024 * 1024) return path;
            }
            return null;
        }
    }

    public static bool IsReady => WhisperCliPath is not null && WhisperModelPath is not null;
    public static bool IsRecording { get { lock (Gate) return _recording; } }

    public static async Task InstallAsync(IProgress<int>? progress = null, CancellationToken ct = default)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Voice Type is Windows-only.");
        var dir = VoiceDirectory;
        Directory.CreateDirectory(dir);
        if (WhisperCliPath is null)
        {
            progress?.Report(2);
            var zip = Path.Combine(dir, "whisper-bin-x64.zip");
            await DownloadAsync(WhisperBinUrl, zip, p => progress?.Report(2 + p * 18 / 100), ct).ConfigureAwait(false);
            progress?.Report(22);
            ZipFile.ExtractToDirectory(zip, dir, overwriteFiles: true);
            try { File.Delete(zip); } catch { }
            if (WhisperCliPath is null) throw new InvalidOperationException("whisper-cli.exe not found after extraction.");
        }
        if (WhisperModelPath is null)
        {
            progress?.Report(25);
            var model = Path.Combine(dir, "ggml-tiny.bin");
            await DownloadAsync(WhisperModelTinyUrl, model, p => progress?.Report(25 + p * 74 / 100), ct).ConfigureAwait(false);
        }
        progress?.Report(100);
    }

    private static async Task DownloadAsync(string url, string destination, Action<int> onProgress, CancellationToken ct)
    {
        var tmp = destination + ".part";
        using var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength ?? 0;
        await using (var input = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
        await using (var output = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
        {
            var buffer = new byte[81920];
            long readTotal = 0;
            int read;
            while ((read = await input.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
            {
                await output.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                readTotal += read;
                if (total > 0) onProgress((int)Math.Clamp(readTotal * 100 / total, 0, 100));
            }
        }
        File.Move(tmp, destination, overwrite: true);
    }

    /// <summary>Mulai rekam mikrofon ke WAV 16 kHz mono 16-bit.</summary>
    public static bool StartRecording()
    {
        if (!OperatingSystem.IsWindows()) return false;
        lock (Gate)
        {
            if (_recording) return true;
            try
            {
                var dir = VoiceDirectory;
                Directory.CreateDirectory(dir);
                var path = Path.Combine(dir, "recording-" + Guid.NewGuid().ToString("N") + ".wav");
                if (!Mci($"open new type waveaudio alias {McAlias}") || !Mci($"set {McAlias} bitspersample 16 channels 1 samplespersec 16000"))
                {
                    Mci($"close {McAlias}");
                    return false;
                }
                if (!Mci($"record {McAlias}"))
                {
                    Mci($"close {McAlias}");
                    return false;
                }
                _recordingPath = path;
                _recording = true;
                return true;
            }
            catch { return false; }
        }
    }

    /// <summary>Stop rekam dan simpan WAV; null jika tidak ada rekaman.</summary>
    public static string? StopRecording()
    {
        lock (Gate)
        {
            if (!_recording) return null;
            _recording = false;
            var path = _recordingPath;
            _recordingPath = null;
            if (path is null) { Mci($"close {McAlias}"); return null; }
            Mci($"stop {McAlias}");
            var ok = Mci($"save {McAlias} \"{path}\"");
            Mci($"close {McAlias}");
            if (!ok || !File.Exists(path)) return null;
            return path;
        }
    }

    public static async Task<string> TranscribeFileAsync(string wavPath, string langHint = "auto", CancellationToken ct = default)
    {
        var cli = WhisperCliPath ?? throw new InvalidOperationException("Local AI engine not installed yet");
        var model = WhisperModelPath ?? throw new InvalidOperationException("Local AI model not installed yet");
        var lang = langHint is "id" or "en" ? langHint : "auto";
        var prefix = Path.ChangeExtension(wavPath, ".out");
        var outTxt = prefix + ".txt";
        try { File.Delete(outTxt); } catch { }
        var psi = new ProcessStartInfo
        {
            FileName = cli,
            WorkingDirectory = Path.GetDirectoryName(cli) ?? VoiceDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var arg in new[] { "-m", model, "-f", wavPath, "-l", lang, "-nt", "-otxt", "-of", prefix, "-np" })
            psi.ArgumentList.Add(arg);
        using var process = Process.Start(psi) ?? throw new InvalidOperationException("Failed starting Whisper");
        var stdoutTask = process.StandardOutput.ReadToEndAsync(ct);
        var stderrTask = process.StandardError.ReadToEndAsync(ct);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(180));
        try { await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false); }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch { }
            throw new TimeoutException("Whisper transcription timed out");
        }
        var stdout = await stdoutTask.ConfigureAwait(false);
        var stderr = await stderrTask.ConfigureAwait(false);
        var raw = File.Exists(outTxt) ? await File.ReadAllTextAsync(outTxt, Encoding.UTF8, ct).ConfigureAwait(false) : stdout;
        try { File.Delete(outTxt); } catch { }
        if (process.ExitCode != 0 && string.IsNullOrWhiteSpace(raw))
            throw new InvalidOperationException("Local AI error: " + (stderr.Split('\n').LastOrDefault(l => l.Trim().Length > 0) ?? "Transcription failed").Trim());
        return CleanTranscript(raw);
    }

    /// <summary>Bersihkan output Whisper: buang [BLANK_AUDIO]/(music), rapatkan spasi, kapital awal.</summary>
    public static string CleanTranscript(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        var parts = new System.Collections.Generic.List<string>();
        foreach (var line in raw.Split('\n'))
        {
            var text = line.Trim();
            while (true)
            {
                var openBracket = text.IndexOf('[');
                var closeBracket = openBracket >= 0 ? text.IndexOf(']', openBracket + 1) : -1;
                if (openBracket >= 0 && closeBracket > openBracket)
                {
                    text = text.Remove(openBracket, closeBracket - openBracket + 1);
                    continue;
                }
                var strippedParen = false;
                var search = 0;
                while (true)
                {
                    var open = text.IndexOf('(', search);
                    if (open < 0) break;
                    var close = text.IndexOf(')', open + 1);
                    if (close < 0) break;
                    var inner = text[(open + 1)..close].ToLowerInvariant();
                    if (inner.Contains("music") || inner.Contains("musik") || inner.Contains("blank") ||
                        inner.Contains("applause") || inner.Contains("silence") || inner.Contains("noise") ||
                        inner.Contains("laughter"))
                    {
                        text = text.Remove(open, close - open + 1);
                        strippedParen = true;
                        break;
                    }
                    search = close + 1;
                }
                if (strippedParen) continue;
                break;
            }
            var collapsed = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            if (collapsed.Length > 0) parts.Add(collapsed);
        }
        var merged = string.Join(' ', parts).Trim();
        if (merged.Length == 0) return "";
        return char.IsLower(merged[0]) ? char.ToUpperInvariant(merged[0]) + merged[1..] : merged;
    }

    private static bool Mci(string command)
    {
        var error = mciSendStringW(command, null, 0, IntPtr.Zero);
        if (error == 0) return true;
        var buffer = new StringBuilder(256);
        mciGetErrorStringW(error, buffer, buffer.Capacity);
        Debug.WriteLine($"[VoiceType] MCI '{command}' failed: {buffer}");
        return false;
    }

    [System.Runtime.InteropServices.DllImport("winmm.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int mciSendStringW(string command, StringBuilder? returnValue, int returnLength, IntPtr callback);

    [System.Runtime.InteropServices.DllImport("winmm.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern bool mciGetErrorStringW(int errorCode, StringBuilder errorText, int errorTextSize);
}
