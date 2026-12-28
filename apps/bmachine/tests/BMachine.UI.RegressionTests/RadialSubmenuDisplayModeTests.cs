using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BMachine.UI.Models;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class RadialSubmenuDisplayModeTests
{
    private static readonly StreamGeometry IconGeometry =
        StreamGeometry.Parse("M2,2 L18,2 L18,18 L2,18 Z");

    private static void Pump(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static RadialMenuWindow OpenWindow(RadialMenuViewModel vm, out RadialMenuItem withIcon, out RadialMenuItem noIcon)
    {
        var window = new RadialMenuWindow { DataContext = vm, Width = 320, Height = 320 };
        window.Show();
        Pump(window);
        vm.VisibleItems.Clear();
        vm.SubmenuItems.Clear();
        withIcon = new RadialMenuItem
        {
            FullName = "TAB SATU", ShortName = "TS", TabId = "tab-1", Angle = 337.5,
            WedgeStartAngle = 315, WedgeSweepAngle = 45, Icon = IconGeometry,
            X = 60, Y = 46, TextRotation = -22.5
        };
        noIcon = new RadialMenuItem
        {
            FullName = "TAB DUA", ShortName = "TD", TabId = "tab-2", Angle = 22.5,
            WedgeStartAngle = 0, WedgeSweepAngle = 45, Icon = null,
            X = 240, Y = 46, TextRotation = 22.5
        };
        vm.SubmenuItems.Add(withIcon);
        vm.SubmenuItems.Add(noIcon);
        Pump(window);
        return window;
    }

    private static Control OuterElement(Panel outer, RadialMenuItem item, Func<Control, bool> match)
        => outer.GetVisualDescendants().OfType<Control>()
            .Where(c => ReferenceEquals(c.DataContext, item))
            .First(match);

    private static bool VisibleIcon(Panel outer, RadialMenuItem item)
        => OuterElement(outer, item, c => c is PathIcon icon && icon.Classes.Contains("outerGlyph")).IsEffectivelyVisible;

    private static bool VisibleShort(Panel outer, RadialMenuItem item)
        => OuterElement(outer, item, c => c is TextBlock tb && tb.Text == item.OuterShortGlyph).IsEffectivelyVisible;

    private static bool VisibleFull(Panel outer, RadialMenuItem item)
        => OuterElement(outer, item, c => c is TextBlock tb && tb.Text == item.FullName).IsEffectivelyVisible;

    private static void AssertRenderable(RadialMenuWindow window)
    {
        Pump(window);
        using var bitmap = new RenderTargetBitmap(new PixelSize(320, 320));
        bitmap.Render(window);
        Assert.Equal(new PixelSize(320, 320), bitmap.PixelSize);
    }

    private static void AssertModeVisuals(Panel outer, RadialMenuViewModel vm, RadialMenuItem withIcon, RadialMenuItem noIcon)
    {
        switch (vm.SubmenuDisplayMode)
        {
            case RadialSubmenuDisplay.Auto:
                Assert.True(VisibleIcon(outer, withIcon));
                Assert.False(VisibleShort(outer, withIcon));
                Assert.True(VisibleFull(outer, withIcon));
                Assert.False(VisibleIcon(outer, noIcon));
                Assert.True(VisibleShort(outer, noIcon));
                Assert.True(VisibleFull(outer, noIcon));
                break;
            case RadialSubmenuDisplay.Text:
                Assert.False(VisibleIcon(outer, withIcon));
                Assert.True(VisibleShort(outer, withIcon));
                Assert.True(VisibleFull(outer, withIcon));
                Assert.False(VisibleIcon(outer, noIcon));
                Assert.True(VisibleShort(outer, noIcon));
                Assert.True(VisibleFull(outer, noIcon));
                break;
            case RadialSubmenuDisplay.Icon:
                Assert.True(VisibleIcon(outer, withIcon));
                Assert.False(VisibleShort(outer, withIcon));
                Assert.False(VisibleFull(outer, withIcon));
                Assert.False(VisibleIcon(outer, noIcon));
                Assert.True(VisibleShort(outer, noIcon));
                Assert.Equal("TD", noIcon.OuterShortGlyph);
                Assert.False(VisibleFull(outer, noIcon));
                var icon = Assert.IsType<PathIcon>(OuterElement(outer, withIcon,
                    c => c is PathIcon path && path.Classes.Contains("outerGlyph")));
                Assert.Equal(new Size(18, 18), icon.Bounds.Size);
                var anchor = icon.GetVisualAncestors().OfType<Grid>().First(grid => grid.Width == 60);
                Assert.Equal(new Point(30, 14), icon.TranslatePoint(new Point(9, 9), anchor));
                Assert.Equal(0, Assert.IsType<RotateTransform>(anchor.RenderTransform).Angle);
                break;
        }
    }

    [AvaloniaFact]
    public void SettingsOptionsUseClearIndonesianLabelsAndDefaultAuto()
    {
        var vm = new SettingsViewModel();
        Assert.Equal(new[] { "Auto", "Text", "Icon" }, vm.RadialSubmenuDisplayOptions.Select(o => o.Value));
        Assert.Equal(new[] { "Otomatis (seperti sekarang)", "Hanya teks", "Hanya ikon" },
            vm.RadialSubmenuDisplayOptions.Select(o => o.Label));
        Assert.Null(vm.SelectedRadialSubmenuDisplayOption);
    }

    [AvaloniaFact]
    public async Task SettingsSelectionPersistsAndRestoresInFreshViewModel()
    {
        var db = new FakeDatabase();
        var app = Application.Current!;
        var previous = app.Resources.ContainsKey(RadialSubmenuDisplay.ResourceKey)
            ? app.Resources[RadialSubmenuDisplay.ResourceKey] : null;
        try
        {
            var vm = new SettingsViewModel(db, () => { });
            await vm.InitializationTask;
            Assert.Equal(RadialSubmenuDisplay.Auto, vm.SelectedRadialSubmenuDisplayOption!.Value);
            Assert.Equal(RadialSubmenuDisplay.Auto, app.Resources[RadialSubmenuDisplay.ResourceKey]);

            vm.SelectedRadialSubmenuDisplayOption = vm.RadialSubmenuDisplayOptions.Single(o => o.Value == RadialSubmenuDisplay.Icon);
            await Task.Yield();
            Assert.Equal(RadialSubmenuDisplay.Icon, await db.GetAsync<string>(RadialSubmenuDisplay.SettingKey));
            Assert.Equal(RadialSubmenuDisplay.Icon, app.Resources[RadialSubmenuDisplay.ResourceKey]);

            var fresh = new SettingsViewModel(db, () => { });
            await fresh.InitializationTask;
            Assert.Equal(RadialSubmenuDisplay.Icon, fresh.SelectedRadialSubmenuDisplayOption!.Value);
            Assert.Equal(RadialSubmenuDisplay.Icon, app.Resources[RadialSubmenuDisplay.ResourceKey]);

            // Setting lain (RadialMenuStyle) tidak ikut berubah.
            Assert.Equal("Default", fresh.RadialMenuStyle);

            fresh.SelectedRadialSubmenuDisplayOption = fresh.RadialSubmenuDisplayOptions.Single(o => o.Value == RadialSubmenuDisplay.Text);
            await Task.Yield();
            var textVm = new SettingsViewModel(db, () => { });
            await textVm.InitializationTask;
            Assert.Equal(RadialSubmenuDisplay.Text, textVm.SelectedRadialSubmenuDisplayOption!.Value);
            Assert.Equal(RadialSubmenuDisplay.Text, await db.GetAsync<string>(RadialSubmenuDisplay.SettingKey));
        }
        finally
        {
            app.Resources[RadialSubmenuDisplay.ResourceKey] = previous ?? RadialSubmenuDisplay.Auto;
        }
    }

    [AvaloniaFact]
    public void EachModeRendersProductionOuterRingWithLiveBindings()
    {
        var vm = new RadialMenuViewModel(new FakeDatabase());
        var window = OpenWindow(vm, out var withIcon, out var noIcon);
        try
        {
            var outer = window.FindControl<Panel>("OuterSubmenuPanel");
            Assert.NotNull(outer);
            Assert.True(vm.HasOuterRing);
            Assert.True(outer!.IsEffectivelyVisible);

            // Live transitions while the same window stays open.
            vm.SubmenuDisplayMode = RadialSubmenuDisplay.Auto;
            Pump(window);
            AssertModeVisuals(outer, vm, withIcon, noIcon);
            AssertRenderable(window);

            vm.SubmenuDisplayMode = RadialSubmenuDisplay.Text;
            Pump(window);
            Assert.Equal(RadialSubmenuDisplay.Text, withIcon.SubmenuDisplayMode);
            Assert.Equal(RadialSubmenuDisplay.Text, noIcon.SubmenuDisplayMode);
            AssertModeVisuals(outer, vm, withIcon, noIcon);
            AssertRenderable(window);

            vm.SubmenuDisplayMode = RadialSubmenuDisplay.Icon;
            Pump(window);
            Assert.Equal(RadialSubmenuDisplay.Icon, withIcon.SubmenuDisplayMode);
            Assert.Equal(RadialSubmenuDisplay.Icon, noIcon.SubmenuDisplayMode);
            AssertModeVisuals(outer, vm, withIcon, noIcon);
            AssertRenderable(window);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task SettingsSelectionUpdatesOpenRadialWindowLiveWithoutReloadCrash()
    {
        var db = new FakeDatabase();
        var app = Application.Current!;
        var previous = app.Resources.ContainsKey(RadialSubmenuDisplay.ResourceKey)
            ? app.Resources[RadialSubmenuDisplay.ResourceKey] : null;
        try
        {
            var settings = new SettingsViewModel(db, () => { });
            await settings.InitializationTask;

            var vm = new RadialMenuViewModel(db);
            var window = OpenWindow(vm, out var withIcon, out var noIcon);
            try
            {
                var outer = window.FindControl<Panel>("OuterSubmenuPanel")!;

                settings.SelectedRadialSubmenuDisplayOption = settings.RadialSubmenuDisplayOptions.Single(o => o.Value == RadialSubmenuDisplay.Text);
                Dispatcher.UIThread.RunJobs();
                Pump(window);
                Assert.Equal(RadialSubmenuDisplay.Text, vm.SubmenuDisplayMode);
                AssertModeVisuals(outer, vm, withIcon, noIcon);

                settings.SelectedRadialSubmenuDisplayOption = settings.RadialSubmenuDisplayOptions.Single(o => o.Value == RadialSubmenuDisplay.Icon);
                Dispatcher.UIThread.RunJobs();
                Pump(window);
                Assert.Equal(RadialSubmenuDisplay.Icon, vm.SubmenuDisplayMode);
                AssertModeVisuals(outer, vm, withIcon, noIcon);
                AssertRenderable(window);

                // Reload scripts path must keep the window alive and mode applied to rebuilt items.
                var newMode = vm.SubmenuDisplayMode;
                vm.ReloadScripts();
                Pump(window);
                Assert.Equal(newMode, vm.SubmenuDisplayMode);
            }
            finally
            {
                window.Close();
            }
        }
        finally
        {
            app.Resources[RadialSubmenuDisplay.ResourceKey] = previous ?? RadialSubmenuDisplay.Auto;
        }
    }

    [Fact]
    public void OuterTemplateAndSourceGuardsPreserveRadiiAndSafeSurfaceLookup()
    {
        var xaml = ReadRepoFile("apps/bmachine/src/BMachine.UI/Views/RadialMenuWindow.axaml");
        Assert.Equal(2, CountOccurrences(xaml, "InnerRadius=\"104\" OuterRadius=\"152\""));
        Assert.Contains("ShowOuterIcon", xaml);
        Assert.Contains("ShowOuterShortName", xaml);
        Assert.Contains("ShowOuterFullName", xaml);
        Assert.Contains("OuterShortGlyph", xaml);
        Assert.Contains("RadialSubmenuDisplayMode", xaml);

        var code = ReadRepoFile("apps/bmachine/src/BMachine.UI/Views/RadialMenuWindow.axaml.cs");
        Assert.Contains("this.FindControl<Grid>(\"RadialSurface\")", code);
        Assert.Contains("vm.UpdateHighlight(pos, Surface.Bounds.Size);", code);

        var settingsXaml = ReadRepoFile("apps/bmachine/src/BMachine.UI/Views/SettingsView.axaml");
        Assert.Contains("RadialSubmenuDisplayComboBox", settingsXaml);
        Assert.Contains("Otomatis", ReadRepoFile("apps/bmachine/src/BMachine.UI/ViewModels/SettingsViewModel.cs"));
        Assert.Contains("Hanya teks", ReadRepoFile("apps/bmachine/src/BMachine.UI/ViewModels/SettingsViewModel.cs"));
        Assert.Contains("Hanya ikon", ReadRepoFile("apps/bmachine/src/BMachine.UI/ViewModels/SettingsViewModel.cs"));
    }

    private static int CountOccurrences(string haystack, string needle)
    {
        int count = 0, i = 0;
        while ((i = haystack.IndexOf(needle, i, StringComparison.Ordinal)) >= 0)
        {
            count++;
            i += needle.Length;
        }
        return count;
    }

    private static string ReadRepoFile(string relativePath)
    {
        var current = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (System.IO.File.Exists(System.IO.Path.Combine(current.FullName, "WORKSPACES.md")))
                return System.IO.File.ReadAllText(System.IO.Path.Combine(current.FullName, relativePath));
            current = current.Parent;
        }
        throw new System.IO.FileNotFoundException($"{relativePath} tidak ditemukan dari {AppContext.BaseDirectory}");
    }
}
