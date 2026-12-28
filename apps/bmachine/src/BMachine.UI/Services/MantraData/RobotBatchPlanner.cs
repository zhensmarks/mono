using System;
using System.Collections.Generic;
using System.Linq;

namespace BMachine.UI.Services.MantraData;

public enum RobotMode
{
    Semua, // proses seluruh data siap dalam satu batch
    Bagi   // dibagi per jumlah batch ATAU maksimum item per batch
}

/// <summary>Pratinjau ukuran tiap batch sebelum Robot dijalankan, mis. 101 data → 51 + 50.</summary>
public sealed class RobotBatchPreview
{
    public RobotMode Mode { get; init; }
    public IReadOnlyList<int> Sizes { get; init; } = Array.Empty<int>();
    public int TotalItems { get; init; }
    public int BatchCount => Sizes.Count;
}

/// <summary>
/// Pemecah batch Robot Semua/Bagi. Robot Bagi menerima jumlah batch ATAU maksimum
/// item per batch (satu saja yang dipakai), sesuai alur Dater.
/// </summary>
public static class RobotBatchPlanner
{
    public static RobotBatchPreview Preview(int totalItems, RobotMode mode, int? batchCount = null, int? maxPerBatch = null)
    {
        if (totalItems < 0) throw new ArgumentOutOfRangeException(nameof(totalItems));
        if (totalItems == 0)
            return new RobotBatchPreview { Mode = mode, Sizes = Array.Empty<int>(), TotalItems = 0 };

        int[] sizes = mode switch
        {
            RobotMode.Semua => new[] { totalItems },
            RobotMode.Bagi when batchCount is int count && maxPerBatch is null => SplitByCount(totalItems, count),
            RobotMode.Bagi when maxPerBatch is int max && batchCount is null => SplitByMax(totalItems, max),
            _ => throw new ArgumentException("Robot Bagi membutuhkan tepat satu dari: jumlah batch ATAU maksimum per batch")
        };
        return new RobotBatchPreview { Mode = mode, Sizes = sizes, TotalItems = totalItems };
    }

    /// <summary>101 data menjadi 51 + 50 untuk 2 batch: sisa dibagikan ke batch terdepan.</summary>
    public static int[] SplitByCount(int totalItems, int batchCount)
    {
        if (batchCount < 1) throw new ArgumentOutOfRangeException(nameof(batchCount), "Jumlah batch minimal 1");
        if (batchCount > totalItems) throw new ArgumentOutOfRangeException(nameof(batchCount), "Jumlah batch melebihi jumlah item siap");
        var baseSize = totalItems / batchCount;
        var remainder = totalItems % batchCount;
        var sizes = new int[batchCount];
        for (int i = 0; i < batchCount; i++)
            sizes[i] = baseSize + (i < remainder ? 1 : 0);
        return sizes;
    }

    public static int[] SplitByMax(int totalItems, int maxPerBatch)
    {
        if (maxPerBatch < 1) throw new ArgumentOutOfRangeException(nameof(maxPerBatch), "Maksimum per batch minimal 1");
        var full = totalItems / maxPerBatch;
        var remainder = totalItems % maxPerBatch;
        var sizes = new List<int>(full + (remainder > 0 ? 1 : 0));
        for (int i = 0; i < full; i++) sizes.Add(maxPerBatch);
        if (remainder > 0) sizes.Add(remainder);
        return sizes.ToArray();
    }
}

/// <summary>Satu batch yang sudah dieksekusi beserta identitas baris yang dikirim.</summary>
public sealed class RobotExecutedBatch
{
    public int BatchIndex { get; }
    public IReadOnlyList<PairRowIdentity> Identities { get; }
    public DateTime CompletedAtUtc { get; }

    internal RobotExecutedBatch(int batchIndex, IReadOnlyList<PairRowIdentity> identities)
    {
        BatchIndex = batchIndex;
        Identities = identities;
        CompletedAtUtc = DateTime.UtcNow;
    }
}

/// <summary>
/// State batch Robot: hanya baris Siap dari PairingPlan yang masuk antrean, tiap baris
/// dieksekusi tepat satu kali, dan Lanjut Batch menunggu operator — Robot tidak
/// menyimpan atau menutup PSD, termasuk ketika ada baris yang gagal.
/// </summary>
public sealed class RobotBatchState
{
    private readonly List<IReadOnlyList<PairRowIdentity>> _batches;
    private readonly HashSet<string> _executed = new(StringComparer.Ordinal);
    private readonly List<RobotExecutedBatch> _history = new();

    public RobotBatchState(IReadOnlyList<PairRowIdentity> readyIdentities, RobotBatchPreview preview)
    {
        if (readyIdentities.Count != preview.TotalItems)
            throw new ArgumentException(
                $"Pratinjau memuat {preview.TotalItems} item tetapi antrean siap berisi {readyIdentities.Count}");
        if (readyIdentities.Select(x => x.ToString()).Distinct().Count() != readyIdentities.Count)
            throw new ArgumentException("Identitas baris ganda pada antrean Robot");

        _batches = new List<IReadOnlyList<PairRowIdentity>>();
        int offset = 0;
        foreach (var size in preview.Sizes)
        {
            _batches.Add(readyIdentities.Skip(offset).Take(size).ToList());
            offset += size;
        }
    }

    public static RobotBatchState FromPlan(PairingPlan plan, RobotMode mode, int? batchCount = null, int? maxPerBatch = null)
    {
        var ready = plan.GetReadyRows().Select(r => r.Identity).ToList();
        return new RobotBatchState(ready, RobotBatchPlanner.Preview(ready.Count, mode, batchCount, maxPerBatch));
    }

    public int TotalBatches => _batches.Count;
    public int CurrentBatchIndex { get; private set; }
    public bool IsComplete => CurrentBatchIndex >= _batches.Count;
    public bool CurrentBatchIsDone { get; private set; }
    public bool CanAdvance => CurrentBatchIsDone && CurrentBatchIndex < _batches.Count;
    public IReadOnlyList<RobotExecutedBatch> ExecutedBatches => _history;

    public IReadOnlyList<PairRowIdentity> CurrentBatch =>
        IsComplete ? Array.Empty<PairRowIdentity>() : _batches[CurrentBatchIndex];

    /// <summary>Batch yang sedang berjalan sudah selesai diproses operator (PSD disimpan/ditutup sendiri).</summary>
    public void MarkBatchDone()
    {
        if (IsComplete)
            throw new InvalidOperationException("Semua batch sudah dieksekusi");
        if (CurrentBatchIsDone)
            throw new InvalidOperationException($"Batch {CurrentBatchIndex + 1} sudah ditandai selesai");
        foreach (var identity in CurrentBatch)
        {
            if (!_executed.Add(identity.ToString()))
                throw new InvalidOperationException($"Baris {identity} dieksekusi dua kali dalam satu proses");
        }
        _history.Add(new RobotExecutedBatch(CurrentBatchIndex, CurrentBatch));
        CurrentBatchIsDone = true;
    }

    /// <summary>Lanjut Batch: hanya boleh setelah batch berjalan ditandai selesai oleh operator.</summary>
    public void AdvanceBatch()
    {
        if (!CanAdvance)
            throw new InvalidOperationException(
                CurrentBatchIsDone
                    ? "Semua batch sudah dieksekusi"
                    : "Lanjut Batch menunggu operator — tandai batch selesai dulu");
        CurrentBatchIndex++;
        CurrentBatchIsDone = false;
    }
}
