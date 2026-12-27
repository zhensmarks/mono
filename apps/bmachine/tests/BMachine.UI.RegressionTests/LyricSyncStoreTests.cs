using System;
using System.IO;
using BMachine.UI.Services;
using Xunit;

namespace BMachine.UI.RegressionTests;

public sealed class LyricSyncStoreTests
{
    [Fact]
    public void PerTrackOffsetRoundTripsAndClamps()
    {
        var dir = Path.Combine(Path.GetTempPath(), "bm-lyric-sync-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            LyricSyncStore.ResetForTests(dir);
            Assert.Equal(0, LyricSyncStore.GetOffset("Judul", "Penyanyi"));
            LyricSyncStore.SetOffset("Judul", "Penyanyi", 0.6);
            Assert.Equal(0.6, LyricSyncStore.GetOffset("Judul", "Penyanyi"));
            Assert.True(File.Exists(Path.Combine(dir, "lyric-sync.json")));

            LyricSyncStore.ResetForTests(dir);
            Assert.Equal(0.6, LyricSyncStore.GetOffset("judul", "PENYANYI"));

            LyricSyncStore.SetOffset("Lagu Lain", "Artis", 99);
            Assert.Equal(30, LyricSyncStore.GetOffset("Lagu Lain", "Artis"));
            LyricSyncStore.SetOffset("Judul", "Penyanyi", 0);
            Assert.Equal(0, LyricSyncStore.GetOffset("Judul", "Penyanyi"));
        }
        finally
        {
            LyricSyncStore.ResetForTests(null);
            try { Directory.Delete(dir, true); } catch { }
        }
    }
}
