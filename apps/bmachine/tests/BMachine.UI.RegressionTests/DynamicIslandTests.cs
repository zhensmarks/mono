using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using BMachine.UI.Services;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.RegressionTests;

public sealed class DynamicIslandTests
{
    [Fact]
    public void NormalizeAndParseUseSafeDefaults()
    {
        Assert.Equal(DynamicIslandAppearance.TopCenter, DynamicIslandAppearance.NormalizePosition(null));
        Assert.Equal(DynamicIslandAppearance.TopCenter, DynamicIslandAppearance.NormalizePosition("bukan-posisi"));
        Assert.Equal(DynamicIslandAppearance.TopLeft, DynamicIslandAppearance.NormalizePosition("TopLeft"));
        Assert.Equal(DynamicIslandAppearance.SizeNormal, DynamicIslandAppearance.NormalizeSize("xxl"));
        Assert.Equal(DynamicIslandAppearance.ContentStats, DynamicIslandAppearance.NormalizeContent(null));
        Assert.True(DynamicIslandAppearance.ParseEnabled(null));
        Assert.False(DynamicIslandAppearance.ParseEnabled("False"));
        Assert.Equal(1.0, DynamicIslandAppearance.ParseOpacity(null));
        Assert.Equal(0.6, DynamicIslandAppearance.ParseOpacity("0.1"));
    }

    [Fact]
    public void MetricsScaleBySizeAndKeepCollapsedPillCompact()
    {
        var small = DynamicIslandAppearance.Metrics(DynamicIslandAppearance.SizeCompact);
        var normal = DynamicIslandAppearance.Metrics(DynamicIslandAppearance.SizeNormal);
        var large = DynamicIslandAppearance.Metrics(DynamicIslandAppearance.SizeLarge);
        Assert.True(small.CollapsedWidth < normal.CollapsedWidth);
        Assert.True(normal.CollapsedWidth < large.CollapsedWidth);
        Assert.True(normal.CollapsedHeight >= 32);
        Assert.True(normal.ExpandedHeight > normal.CollapsedHeight);
        Assert.True(normal.ExpandedWidth > normal.CollapsedWidth);
    }

    [Theory]
    [InlineData("TopCenter", 0)]
    [InlineData("TopLeft", 0)]
    [InlineData("TopRight", 0)]
    [InlineData("BottomCenter", 0)]
    public void PlaceKeepsPillInsideTheWorkArea(string position, double _)
    {
        const double areaX = 0, areaY = 0, areaW = 1920, areaH = 1040;
        const double w = 196, h = 36;
        var (x, y) = DynamicIslandAppearance.Place(position, w, h, areaX, areaY, areaW, areaH, 10);
        Assert.InRange(x, areaX + 16, areaX + areaW - w - 16);
        Assert.InRange(y, areaY + 8, areaY + areaH - h - 16);
        if (position == "TopLeft") Assert.Equal(areaX + 16, x);
        if (position == "TopRight") Assert.Equal(areaX + areaW - w - 16, x);
        if (position == "BottomCenter") Assert.Equal(areaY + areaH - h - 16, y);
        else Assert.Equal(areaY + 10, y);
    }

    [Theory]
    [InlineData(40)] // Taskbar docked at the top.
    [InlineData(0)]  // No top taskbar.
    [InlineData(-1040)] // Working area on a monitor above the primary.
    public void HiddenLineAnchorsToTopOfWorkAreaWithoutPillMargin(int workTop)
    {
        var (_, y) = DynamicIslandAppearance.Place(DynamicIslandAppearance.TopCenter, DynamicIslandMetrics.LineWidth, DynamicIslandMetrics.LineHeight,
            0, workTop, 1920, 1040, 10, isLine: true);
        Assert.Equal(workTop, y);
        Assert.Equal(44, DynamicIslandMetrics.LineWidth);
        Assert.Equal(4, DynamicIslandMetrics.LineHeight);
    }

    [AvaloniaFact]
    public async Task SettingsDynamicIslandPagePersistsAndRestoresPreview()
    {
        var db = new FakeDatabase();
        var vm = new SettingsViewModel(db, () => { }, allowExternalIntegrations: false);
        await vm.InitializationTask;

        vm.SelectedMenuIndex = 8;
        Assert.True(vm.IsDynamicIslandSelected);
        Assert.True(vm.IsDynamicIslandVisible);

        vm.IsDynamicIslandEnabled = false;
        vm.IsDynamicIslandEnabled = true;
        vm.DynamicIslandPositionIndex = 3; // Bawah tengah
        vm.DynamicIslandSizeIndex = 2;     // Large
        vm.DynamicIslandContentIndex = 0;  // Minimal
        vm.DynamicIslandAutoHide = false;
        vm.DynamicIslandFullscreenAutoHide = false;
        vm.DynamicIslandOpacityPercent = 70;

        Assert.Equal("True", await db.GetAsync<string>(DynamicIslandAppearance.SettingKey));
        Assert.Equal(DynamicIslandAppearance.BottomCenter, await db.GetAsync<string>(DynamicIslandAppearance.PositionKey));
        Assert.Equal(DynamicIslandAppearance.SizeLarge, await db.GetAsync<string>(DynamicIslandAppearance.SizeKey));
        Assert.Equal(DynamicIslandAppearance.ContentMinimal, await db.GetAsync<string>(DynamicIslandAppearance.ContentKey));
        Assert.Equal("False", await db.GetAsync<string>(DynamicIslandAppearance.AutoHideKey));
        Assert.Equal("False", await db.GetAsync<string>(DynamicIslandAppearance.FullscreenAutoHideKey));
        Assert.Equal("0.70", await db.GetAsync<string>(DynamicIslandAppearance.OpacityKey));
        Assert.Equal(DynamicIslandAppearance.BottomCenter, vm.DynamicIslandPreview.Position);
        Assert.Equal(DynamicIslandAppearance.SizeLarge, vm.DynamicIslandPreview.Size);
        Assert.Equal(DynamicIslandAppearance.ContentMinimal, vm.DynamicIslandPreview.Content);
        Assert.False(vm.DynamicIslandPreview.ShowStats);
        Assert.Equal(0.7, vm.DynamicIslandPreview.Opacity, 3);

        var reopened = new SettingsViewModel(db, () => { }, allowExternalIntegrations: false);
        await reopened.InitializationTask;
        Assert.True(reopened.IsDynamicIslandEnabled);
        Assert.Equal(3, reopened.DynamicIslandPositionIndex);
        Assert.Equal(2, reopened.DynamicIslandSizeIndex);
        Assert.Equal(0, reopened.DynamicIslandContentIndex);
        Assert.False(reopened.DynamicIslandAutoHide);
        Assert.False(reopened.DynamicIslandFullscreenAutoHide);
        Assert.Equal(0.7, reopened.DynamicIslandOpacity, 3);
    }

    [AvaloniaFact]
    public async Task DynamicIslandPageRendersInsideSettingsAndToggleExpandsPreview()
    {
        var vm = new SettingsViewModel(new FakeDatabase(), () => { }, allowExternalIntegrations: false);
        await vm.InitializationTask;
        vm.SelectedMenuIndex = 8;
        var view = new SettingsView { DataContext = vm };
        var window = new Window { Content = view, Width = 1100, Height = 700 };
        try
        {
            window.Show();
            window.UpdateLayout();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            var surface = view.FindControl<BMachine.UI.Controls.DynamicIslandSurface>("DynamicIslandPreviewSurface");
            Assert.NotNull(surface);
            Assert.False(vm.DynamicIslandPreview.IsExpanded);
            vm.DynamicIslandPreview.ToggleExpanded();
            Assert.True(vm.DynamicIslandPreview.IsExpanded);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task ServiceRestoresSavedStateAndSwitchesWithoutTouchingWindowVisibilityOnLoad()
    {
        var db = new FakeDatabase();
        await db.SetAsync(DynamicIslandAppearance.SettingKey, "False");
        await db.SetAsync(DynamicIslandAppearance.PositionKey, DynamicIslandAppearance.TopRight);
        await db.SetAsync(DynamicIslandAppearance.SizeKey, DynamicIslandAppearance.SizeCompact);
        await db.SetAsync(DynamicIslandAppearance.ContentKey, DynamicIslandAppearance.ContentFull);
        await db.SetAsync(DynamicIslandAppearance.AutoHideKey, "False");
        await db.SetAsync(DynamicIslandAppearance.OpacityKey, "0.80");
        await db.SetAsync(IslandPageCatalog.SettingKey, "media,home,calendar");

        var service = DynamicIslandService.Current;
        await service.LoadAsync(db);

        Assert.False(service.ViewModel.IsEnabled);
        Assert.Equal(DynamicIslandAppearance.TopRight, service.ViewModel.Position);
        Assert.Equal(DynamicIslandAppearance.SizeCompact, service.ViewModel.Size);
        Assert.Equal(DynamicIslandAppearance.ContentFull, service.ViewModel.Content);
        Assert.Equal(new[] { "media", "home", "calendar", "water", "transfer" }, service.ViewModel.PinnedPages.Select(page => page.Id));
        Assert.False(service.ViewModel.AutoHide);
        Assert.Equal(0.8, service.ViewModel.Opacity, 3);

        service.ViewModel.MovePinnedPage("calendar", 0);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal("calendar,media,home,water,transfer", await db.GetAsync<string>(IslandPageCatalog.SettingKey));

        await service.SetPositionAsync(DynamicIslandAppearance.TopLeft);
        Assert.Equal(DynamicIslandAppearance.TopLeft, await db.GetAsync<string>(DynamicIslandAppearance.PositionKey));
        Assert.Equal(DynamicIslandAppearance.TopLeft, service.ViewModel.Position);
        await service.SetEnabledAsync(false);
        Assert.False(service.ViewModel.IsEnabled);
        Assert.Equal("False", await db.GetAsync<string>(DynamicIslandAppearance.SettingKey));
    }
}
