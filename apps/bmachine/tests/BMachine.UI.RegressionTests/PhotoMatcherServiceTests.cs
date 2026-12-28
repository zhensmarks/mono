using System;
using System.IO;
using System.Linq;
using BMachine.UI.Services.MantraData;
using Xunit;

namespace BMachine.UI.RegressionTests;

/// <summary>
/// Kontrak pairing deterministik Mantra Data (port Dater v0.15.33):
/// - FindBestMatch: hasil AMBIGU (dua kandidat seri di atas ambang) TIDAK boleh IsPassed.
/// - MatchAll: foto yang sama terpilih untuk lebih dari satu data (FOTO GANDA) TIDAK boleh IsPassed.
/// - bdater_process.jsx: revisi dengan foto opsional tidak boleh menyentuh photo.name
///   saat photo null, ownership completed/gagal harus jelas, dan Robot tidak boleh
///   menyimpan/menutup PSD sukses (PANDUAN Dater: "tidak menyimpan dan tidak menutup").
/// Tes ini murni logika — tidak menjalankan Photoshop.
/// </summary>
public class PhotoMatcherServiceTests : IDisposable
{
    private readonly string _root;

    public PhotoMatcherServiceTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "bmx-photomatch-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private string Photo(string name)
    {
        var path = Path.Combine(_root, name);
        File.WriteAllText(path, "stub");
        return path;
    }

    [Fact]
    public void FindBestMatch_UniqueExactMatch_Passes()
    {
        var svc = new PhotoMatcherService();
        var photos = new List<string> { Photo("budi santoso.jpg"), Photo("sari dewi.jpg") };

        var result = svc.FindBestMatch("Budi Santoso", photos);

        Assert.True(result.IsPassed);
        Assert.Equal("PERSIS", result.Status);
        Assert.EndsWith("budi santoso.jpg", result.MatchedFilePath, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void FindBestMatch_AmbiguousCandidates_DoesNotPass()
    {
        var svc = new PhotoMatcherService();
        // "(2)" dibuang normalisasi, jadi dua file ini seri skor 100 -> AMBIGU.
        var photos = new List<string> { Photo("budi santoso.jpg"), Photo("budi santoso (2).jpg") };

        var result = svc.FindBestMatch("Budi Santoso", photos);

        Assert.Equal("AMBIGU", result.Status);
        Assert.False(result.IsPassed);
        Assert.NotNull(result.MatchedFilePath); // tetap ditampilkan untuk review manual
        Assert.Contains("Kandidat kedua", result.Note);
    }

    [Fact]
    public void FindBestMatch_BelowThreshold_DoesNotPass()
    {
        var svc = new PhotoMatcherService();
        var photos = new List<string> { Photo("xyz qqq vvv.jpg") };

        var result = svc.FindBestMatch("Budi Santoso", photos);

        Assert.False(result.IsPassed);
        Assert.Equal("PERLU REVIEW", result.Status);
    }

    [Fact]
    public void FindBestMatch_EmptyName_DoesNotPass()
    {
        var svc = new PhotoMatcherService();
        var result = svc.FindBestMatch("   ", new List<string> { Photo("budi.jpg") });

        Assert.False(result.IsPassed);
        Assert.Equal("NAMA KOSONG", result.Status);
    }

    [Fact]
    public void FindBestMatch_NoPhotos_DoesNotPass()
    {
        var svc = new PhotoMatcherService();
        var result = svc.FindBestMatch("Budi Santoso", new System.Collections.Generic.List<string>());

        Assert.False(result.IsPassed);
        Assert.Equal("TIDAK ADA", result.Status);
    }

    [Fact]
    public void MatchAll_DistinctPhotos_EachRowPasses()
    {
        var svc = new PhotoMatcherService();
        var photos = new List<string> { Photo("budi santoso.jpg"), Photo("sari dewi.jpg") };

        var results = svc.MatchAll(new List<string> { "Budi Santoso", "Sari Dewi" }, photos);

        Assert.Equal(2, results.Count);
        Assert.All(results, r => Assert.True(r.IsPassed, r.Status));
        Assert.DoesNotContain(results, r => r.Status == "FOTO GANDA");
    }

    [Fact]
    public void MatchAll_SamePhotoWinsForTwoRows_BothFailAndFlagged()
    {
        var svc = new PhotoMatcherService();
        var photos = new List<string> { Photo("budi santoso.jpg"), Photo("sari dewi.jpg") };
        // Dua baris nama sama persis: keduanya menang pada file yang sama
        // (rank deterministik by path) -> FOTO GANDA, tidak boleh lolos otomatis.
        var results = svc.MatchAll(new List<string> { "Budi Santoso", "Budi Santoso" }, photos);

        Assert.Equal(2, results.Count);
        Assert.All(results, r =>
        {
            Assert.Equal("FOTO GANDA", r.Status);
            Assert.False(r.IsPassed);
        });
    }

    [Fact]
    public void MatchAll_AmbiguousRow_DoesNotPass()
    {
        var svc = new PhotoMatcherService();
        var photos = new List<string> { Photo("budi santoso.jpg"), Photo("budi santoso (2).jpg") };

        var results = svc.MatchAll(new List<string> { "Budi Santoso" }, photos);

        var row = results.Single();
        Assert.Equal("AMBIGU", row.Status);
        Assert.False(row.IsPassed);
    }

    [Fact]
    public void MatchAll_MultilineCellUsesFirstLineOnly()
    {
        var svc = new PhotoMatcherService();
        var photos = new List<string> { Photo("sari dewi.jpg") };

        var results = svc.MatchAll(new List<string> { "Sari Dewi\n1029384756\nBogor" }, photos);

        var row = results.Single();
        Assert.True(row.IsPassed);
    }

    // ------------------------------------------------------------------
    // Kontrak sumber bdater_process.jsx (tanpa menjalankan Photoshop).
    // ------------------------------------------------------------------
    private static string ReadBdaterScript()
    {
        // Cari apps/bmachine/Scripts/bdater_process.jsx dari bin test ke atas.
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (var d = dir; d != null; d = d.Parent)
        {
            var candidate = Path.Combine(d.FullName, "Scripts", "bdater_process.jsx");
            if (File.Exists(candidate)) return File.ReadAllText(candidate);
        }
        throw new FileNotFoundException("bdater_process.jsx tidak ditemukan dari " + dir.FullName);
    }

    [Fact]
    public void BdaterScript_ReportNeverTouchesPhotoNameWithoutGuard()
    {
        var jsx = ReadBdaterScript();

        // Tidak ada penyebutan photo.name yang langsung di-decode tanpa guard
        // (baik bentuk "photo ? decodeName(photo.name)" maupun "photoLabel").
        Assert.DoesNotContain(": decodeName(photo.name)", jsx);
        // Guard yang benar ada:
        Assert.Contains("photo ? decodeName(photo.name)", jsx);
        Assert.Contains("var photoLabel = photo ? decodeName(photo.name) : \"(tanpa foto)\"", jsx);
    }

    [Fact]
    public void BdaterScript_CompletedOnlySetAfterSuccessBookkeeping()
    {
        var jsx = ReadBdaterScript();

        // completed = true harus setelah blok pencatatan sukses (pageReport push),
        // supaya kegagalan pencatatan tidak meninggalkan dokumen "setengah sukses".
        var completedAt = jsx.IndexOf("completed = true", StringComparison.Ordinal);
        var reportPush = jsx.IndexOf("pageReport.items.push({", completedAt - 900, StringComparison.Ordinal);
        Assert.True(completedAt > 0);
        Assert.True(reportPush >= 0 && reportPush < completedAt,
            "completed = true harus berada setelah pencatatan pageReport sukses");
    }

    [Fact]
    public void BdaterScript_RobotNeverSavesOrClosesSuccessfulDocs()
    {
        var jsx = ReadBdaterScript();

        // PANDUAN Dater: "Robot ... tidak menyimpan dan tidak menutup dokumen Photoshop."
        // Tidak boleh ada penyimpanan apa pun.
        Assert.DoesNotContain("SaveOptions.SAVECHANGES", jsx);
        Assert.DoesNotContain("SaveOptions.SAVECHANGESDONOTSAVE", jsx);
        Assert.DoesNotContain(".save(", jsx.ToLowerInvariant());
        Assert.DoesNotContain("executeAction(stringIDToTypeID(\"save\"", jsx);

        // Close hanya untuk dokumen yang GAGAL (completed == false).
        var closeIdx = jsx.IndexOf("doc.close(SaveOptions.DONOTSAVECHANGES)", StringComparison.Ordinal);
        Assert.True(closeIdx > 0, "close harus ada untuk jalur gagal");
        var guardIdx = jsx.LastIndexOf("!completed", closeIdx, StringComparison.Ordinal);
        Assert.True(guardIdx > 0 && closeIdx - guardIdx < 60, "doc.close harus di-guard oleh !completed");
    }
}
