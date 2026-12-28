using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using BMachine.UI.Services;
using BMachine.UI.ViewModels;
using Xunit;

namespace BMachine.UI.RegressionTests;

[Collection("Localization runtime")]
public sealed class MantraNamaLocalizationTests : LocalizationRuntimeTestBase
{
    [AvaloniaFact]
    public async Task AdvancedFiltersKeepSelectionSemanticsWhenLocaleChanges()
    {
        var service = new LanguageService(new FakeDatabase());
        await service.SetLanguageAsync("en-US");
        LocalizationRuntime.SetCurrent(service);
        var vm = new MantraNamaViewModel();

        Assert.Equal(new[] { "All suggestions", "Unreviewed / uncertain", "Conflicts", "Unpaired" }, vm.AdvancedPairFilterOptions);
        Assert.Equal("All suggestions", vm.AdvancedPairFilter);
        Assert.Equal(new[] { "Name / No.", "Type" }, vm.SortOptions);
        Assert.Equal("Name / No.", vm.AdvancedReferenceSortBy);
        Assert.Equal(new[] { "All images", "JPG / JPEG", "PNG", "WEBP", "BMP", "GIF" }, vm.AdvancedFileFilters);
        Assert.Equal("All images", vm.AdvancedReferenceFilter);
        var pair = new AdvancedRenamePair();
        pair.SetPlanIssue("satu file sumber dipakai lebih dari sekali");
        vm.AdvancedPairs.Add(pair);
        Assert.Equal("Conflict: One source file is used more than once", pair.Status);

        vm.IsThumbnailMode = true;
        vm.AdvancedPairFilter = "Conflicts";
        Assert.Single(vm.VisibleAdvancedPairs);
        Assert.True(pair.IsConflict);
        vm.AdvancedPairFilter = "Unpaired";
        Assert.True(vm.ShowUnmatchedFiles);
        vm.AdvancedReferenceFilter = "PNG";
        vm.AdvancedReferenceSortBy = "Type";

        await service.SetLanguageAsync("id-ID");
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new[] { "Semua usulan", "Belum ditinjau / ragu", "Konflik", "Tanpa pasangan" }, vm.AdvancedPairFilterOptions);
        Assert.Equal("Tanpa pasangan", vm.AdvancedPairFilter);
        Assert.True(vm.ShowUnmatchedFiles);
        Assert.Equal(new[] { "Nama / No.", "Jenis file" }, vm.SortOptions);
        Assert.Equal("Jenis file", vm.AdvancedReferenceSortBy);
        Assert.Equal(new[] { "Semua gambar", "JPG / JPEG", "PNG", "WEBP", "BMP", "GIF" }, vm.AdvancedFileFilters);
        Assert.Equal("Semua gambar", vm.AdvancedTargetFilter);
        Assert.Equal("PNG", vm.AdvancedReferenceFilter);
        Assert.Equal("Konflik: Satu file sumber dipakai lebih dari sekali", pair.Status);
        Assert.True(pair.IsConflict);
    }

    [AvaloniaFact]
    public async Task LocaleSwitchPreservesPairsInListMode()
    {
        var service = new LanguageService(new FakeDatabase());
        await service.SetLanguageAsync("en-US");
        LocalizationRuntime.SetCurrent(service);
        var vm = new MantraNamaViewModel();
        var pair = new AdvancedRenamePair { IsReviewed = true };
        vm.AdvancedPairs.Add(pair);

        await service.SetLanguageAsync("id-ID");
        Dispatcher.UIThread.RunJobs();

        Assert.Same(pair, Assert.Single(vm.AdvancedPairs));
        Assert.True(pair.IsReviewed);
        Assert.Equal("Nama / No.", vm.AdvancedReferenceSortBy);
    }

    [AvaloniaFact]
    public async Task UnmatchedCopyAndCountsRefreshWhenLocaleChanges()
    {
        var service = new LanguageService(new FakeDatabase());
        await service.SetLanguageAsync("en-US");
        LocalizationRuntime.SetCurrent(service);
        var root = Path.Combine(Path.GetTempPath(), "mantra-nama-l10n-" + Guid.NewGuid().ToString("N"));
        var references = Directory.CreateDirectory(Path.Combine(root, "references")).FullName;
        var targets = Directory.CreateDirectory(Path.Combine(root, "targets")).FullName;
        try
        {
            File.WriteAllBytes(Path.Combine(references, "ref.png"), Array.Empty<byte>());
            File.WriteAllBytes(Path.Combine(targets, "photo-a.png"), Array.Empty<byte>());
            File.WriteAllBytes(Path.Combine(targets, "photo-b.png"), Array.Empty<byte>());
            var vm = new MantraNamaViewModel();
            vm.AutoPairEnabled = false;
            vm.SetAdvancedReferenceDirectory(references);
            vm.SetAdvancedTargetDirectory(targets);
            vm.ClearAdvancedPairsCommand.Execute(null);

            Assert.Equal(3, vm.AdvancedUnmatchedFiles.Count);
            Assert.Contains("Unpaired references (1): ref.png", vm.AdvancedUnmatchedSummary);
            Assert.Contains("Unpaired photos (2): photo-a.png, photo-b.png", vm.AdvancedUnmatchedSummary);

            await service.SetLanguageAsync("id-ID");
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(3, vm.AdvancedUnmatchedFiles.Count);
            Assert.Equal("Referensi", vm.AdvancedUnmatchedFiles.Single(file => file.FileName == "ref.png").Side);
            Assert.Contains("Referensi tanpa pasangan (1): ref.png", vm.AdvancedUnmatchedSummary);
            Assert.Contains("Foto tanpa pasangan (2): photo-a.png, photo-b.png", vm.AdvancedUnmatchedSummary);

            await service.SetLanguageAsync("en-US");
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Reference", vm.AdvancedUnmatchedFiles.Single(file => file.FileName == "ref.png").Side);
            Assert.Contains("Unpaired references (1): ref.png", vm.AdvancedUnmatchedSummary);
            Assert.Contains("Unpaired photos (2): photo-a.png, photo-b.png", vm.AdvancedUnmatchedSummary);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
