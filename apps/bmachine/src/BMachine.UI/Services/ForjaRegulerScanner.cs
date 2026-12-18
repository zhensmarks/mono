namespace BMachine.UI.Services;

public interface IForjaRegulerScanner
{
    Task<Dictionary<string, long>> MonthsAsync(string root, CancellationToken token);
    Task<List<ForjaSchoolRow>> ScanMonthAsync(string path, CancellationToken token);
}

/// <summary>Two actual I/O workers maximum, including timed-out SMB calls. A timeout
/// abandons the result, not the worker slot: repeated refresh cannot multiply blocked threads.</summary>
public sealed class ForjaRegulerScanner : IForjaRegulerScanner
{
    private static readonly SemaphoreSlim Workers = new(2);
    private static async Task<T> Run<T>(Func<CancellationToken, T> work, CancellationToken token)
    {
        var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        // 120 dtk per panggilan: daftar 1 bulan (ratusan sekolah di share SMB) butuh belasan sampai
        // puluhan detik; batas lama 8 dtk membatalkan bulan yang belum selesai lalu menandainya 0.
        deadline.CancelAfter(TimeSpan.FromSeconds(120));
        var waitToken = deadline.Token;
        var task = Task.Run(async () =>
        {
            bool acquired = false;
            try
            {
                await Workers.WaitAsync(waitToken).ConfigureAwait(false); acquired = true;
                waitToken.ThrowIfCancellationRequested(); return work(waitToken);
            }
            finally { if (acquired) Workers.Release(); deadline.Dispose(); }
        });
        _ = task.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
        try { return await task.WaitAsync(waitToken).ConfigureAwait(false); }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        { throw new TimeoutException("Batas waktu baca Folder Reguler tercapai; cache dipertahankan."); }
    }
    public Task<Dictionary<string, long>> MonthsAsync(string root, CancellationToken token)
        => Run(_ => ForjaRegulerCache.Fingerprints(root), token);
    public Task<List<ForjaSchoolRow>> ScanMonthAsync(string path, CancellationToken token)
        => Run(ct => ForjaRegulerInventory.ScanMonth(path, ct), token);
}
