using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using BMachine.UI.Models.MantraData;

namespace BMachine.UI.Services.MantraData;

/// <summary>Satu baris yang dikirim Robot ke jalur Photoshop: field data + pasangan eksplisit.</summary>
public sealed record RobotDispatchRow(IReadOnlyDictionary<string, string> Fields, string PhotoPath, string PsdFile)
{
    public string Name => Fields.TryGetValue("NAMA", out var n) ? n
        : Fields.FirstOrDefault(kv => kv.Key.Trim().Equals("NAMA", StringComparison.OrdinalIgnoreCase)).Value ?? "";
}

public sealed record RobotDispatchEnvelope(
    string BatchLabel,
    IReadOnlyList<RobotDispatchRow> Rows,
    string PsdDir,
    string PhotoDir);

public sealed class RobotDispatchResult
{
    public bool Ok { get; init; }
    public int Sent { get; init; }
    public int Skipped { get; init; }
    public string Message { get; init; } = string.Empty;
    public IReadOnlyList<string> Errors { get; init; } = Array.Empty<string>();
}

/// <summary>
/// Jalur pengiriman Robot. Pemanggil (ViewModel) yang memegang gate:
/// antrean batch, status Lanjut Batch, dan mode mock/live semuanya
/// diputuskan sebelum SendAsync dipanggil.
/// </summary>
public interface IRobotDispatcher
{
    Task<RobotDispatchResult> SendAsync(RobotDispatchEnvelope envelope, IProgress<string>? progress = null, CancellationToken ct = default);
}

/// <summary>
/// Dispatcher uji: tidak menyentuh Photoshop sama sekali. Mencatat setiap batch
/// yang dikirim supaya test bisa membuktikan pengiriman ber-gerbang (satu batch
/// per eksekusi, Lanjut menunggu operator, tiap baris tepat satu kali).
/// </summary>
public sealed class MockRobotDispatcher : IRobotDispatcher
{
    public sealed record SentBatch(string BatchLabel, IReadOnlyList<string> RowNames);

    private readonly object _lock = new();
    private readonly List<SentBatch> _sent = new();

    /// <summary>Bila true, pengiriman berikutnya gagal (untuk menguji jalur gagal-aman).</summary>
    public bool FailNextSend { get; set; }

    public IReadOnlyList<SentBatch> Sent
    {
        get { lock (_lock) return _sent.ToList(); }
    }

    public int TotalRowsSent
    {
        get { lock (_lock) return _sent.Sum(b => b.RowNames.Count); }
    }

    public void Reset()
    {
        lock (_lock) _sent.Clear();
        FailNextSend = false;
    }

    public Task<RobotDispatchResult> SendAsync(RobotDispatchEnvelope envelope, IProgress<string>? progress = null, CancellationToken ct = default)
    {
        if (envelope.Rows.Count == 0)
            return Task.FromResult(new RobotDispatchResult { Ok = false, Message = "Amplop kosong — tidak ada yang dikirim" });

        if (FailNextSend)
        {
            FailNextSend = false;
            return Task.FromResult(new RobotDispatchResult
            {
                Ok = false,
                Message = "Dispatcher mock sengaja gagal — jalur gagal-aman",
                Errors = new[] { "injected-failure" }
            });
        }

        var names = envelope.Rows.Select(r => r.Name).ToList();
        lock (_lock) _sent.Add(new SentBatch(envelope.BatchLabel, names));
        progress?.Report($"[MOCK] {envelope.BatchLabel}: {names.Count} baris dikirim (tanpa Photoshop)");
        return Task.FromResult(new RobotDispatchResult
        {
            Ok = true,
            Sent = envelope.Rows.Count,
            Message = $"{envelope.BatchLabel}: {envelope.Rows.Count} baris terkirim (mock)"
        });
    }
}

/// <summary>
/// Pengirim live. Pemanggilan RunProcessAsync hanya diizinkan lewat
/// <see cref="SendAsync"/> setelah pemanggil MEMBUKTIKAN:
/// 1) mode live di-arm secara eksplisit (<paramref name="allowLive"/>),
/// 2) JSX bdater_process.jsx masih memakai pemetaan ketat (diverifikasi terpisah),
/// 3) setiap baris punya PSD eksplisit dan foto yang benar-benar ada di disk.
/// Syarat apa pun gagal → tolak kirim (fail closed), tanpa proses Photoshop.
/// </summary>
public sealed class RobotPhotoshopDispatcher : IRobotDispatcher
{
    private readonly Func<string, string, string, Task<ProcessReport>>? _runnerOverride;

    public RobotPhotoshopDispatcher(Func<string, string, string, Task<ProcessReport>>? runnerOverride = null)
    {
        _runnerOverride = runnerOverride;
    }

    /// <summary>Marker pemetaan ketat yang WAJIB ada di JSX dan bridge sebelum kirim live.</summary>
    public static readonly string[] RequiredJsxMarkers =
    {
        "strictMatch = inputs.strictMatch === true",
        "cfg.strict_match === true",
        "if (strictMatch && usedRowIdx[rIdx]) continue",
        "if (!entry && !strictMatch &&",
        "if (!entry && !strictMatch) {"
    };

    public static bool StrictMappingVerified(string? jsxPath)
    {
        if (string.IsNullOrEmpty(jsxPath) || !File.Exists(jsxPath)) return false;
        var jsx = File.ReadAllText(jsxPath);
        return RequiredJsxMarkers.All(m => jsx.Contains(m, StringComparison.Ordinal));
    }

    public static bool BridgeStrictFlagVerified(string bridgeSourcePath)
    {
        if (string.IsNullOrEmpty(bridgeSourcePath) || !File.Exists(bridgeSourcePath)) return false;
        var src = File.ReadAllText(bridgeSourcePath);
        return src.Contains("strict_match = true", StringComparison.Ordinal);
    }

    public async Task<RobotDispatchResult> SendAsync(RobotDispatchEnvelope envelope, IProgress<string>? progress = null, CancellationToken ct = default)
    {
        var errors = new List<string>();

        // Gate 1: tidak ada baris → jangan pernah buka Photoshop.
        if (envelope.Rows.Count == 0)
        {
            errors.Add("Amplop kosong — tidak ada yang dikirim");
            return new RobotDispatchResult { Ok = false, Errors = errors, Message = "Ditolak: amplop kosong" };
        }

        // Gate 2: folder sumber harus nyata.
        if (string.IsNullOrWhiteSpace(envelope.PsdDir) || !Directory.Exists(envelope.PsdDir))
            errors.Add($"Folder PSD tidak ada: '{envelope.PsdDir}'");
        if (string.IsNullOrWhiteSpace(envelope.PhotoDir) || !Directory.Exists(envelope.PhotoDir))
            errors.Add($"Folder foto tidak ada: '{envelope.PhotoDir}'");

        // Gate 3: tiap baris wajib pasangan eksplisit yang ada di disk.
        foreach (var row in envelope.Rows)
        {
            if (string.IsNullOrWhiteSpace(row.PsdFile))
                errors.Add($"Baris '{row.Name}' tanpa PSD eksplisit — ditolak");
            if (string.IsNullOrWhiteSpace(row.PhotoPath) || !File.Exists(row.PhotoPath))
                errors.Add($"Baris '{row.Name}' tanpa foto yang ada di disk — ditolak");
        }

        if (errors.Count > 0)
        {
            return new RobotDispatchResult
            {
                Ok = false,
                Errors = errors,
                Message = $"Kirim DITOLAK (fail closed): {errors.Count} masalah"
            };
        }

        var daterDir = Path.Combine(Path.GetDirectoryName(envelope.PsdDir) ?? envelope.PsdDir, "DATER");
        Directory.CreateDirectory(daterDir);
        var jsonPath = Path.Combine(daterDir, "yb_process_data_table.json");

        var header = envelope.Rows[0].Fields.Keys.ToList();
        var payload = new
        {
            header,
            rows = envelope.Rows.Select(r =>
            {
                var dict = new Dictionary<string, string>(r.Fields);
                dict["_MATCHED_PHOTO_PATH"] = r.PhotoPath;
                dict["_MATCHED_PSD_FILE"] = r.PsdFile;
                return dict;
            }).ToList()
        };
        await File.WriteAllTextAsync(jsonPath, JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }), ct);

        progress?.Report($"[LIVE] {envelope.BatchLabel}: {envelope.Rows.Count} baris dikirim ke Photoshop...");
        try
        {
            var report = _runnerOverride is not null
                ? await _runnerOverride(jsonPath, envelope.PsdDir, envelope.PhotoDir)
                : throw new InvalidOperationException(
                    "RobotPhotoshopDispatcher membutuhkan runner Photoshop nyata yang disuntikkan. " +
                    "Tanpa runner terbukti, kirim live tidak pernah dijalankan (fail closed).");

            return new RobotDispatchResult
            {
                Ok = report.Done && report.Errors.Count == 0,
                Sent = report.RowsProcessed,
                Skipped = Math.Max(0, envelope.Rows.Count - report.RowsProcessed),
                Message = $"{envelope.BatchLabel}: {report.RowsProcessed} baris diproses Photoshop",
                Errors = report.Errors
            };
        }
        catch (Exception ex)
        {
            return new RobotDispatchResult { Ok = false, Errors = new[] { ex.Message }, Message = "Gagal kirim live: " + ex.Message };
        }
    }
}
