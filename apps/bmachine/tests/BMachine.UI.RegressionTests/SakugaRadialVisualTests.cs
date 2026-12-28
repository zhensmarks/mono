using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using BMachine.UI.Controls;
using BMachine.UI.Models;
using BMachine.UI.Services;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.RegressionTests;

[Collection(RadialTestAppData.CollectionName)]
public class SakugaRadialVisualTests
{
    [AvaloniaTheory]
    [InlineData(false, "Default")]
    [InlineData(true, "Ink")]
    [InlineData(false, "Compact")]
    public async System.Threading.Tasks.Task SakugaFaceIsSolidOutlinedAndRestoresManualRadialStyle(bool light, string radialStyle)
    {
        using var appData = RadialTestAppData.Create();
        var app = Application.Current!;
        var previous = app.Resources["RadialMenuStyle"];
        var service = await TestLicensedSakuga.CreateThemeAsync();
        AppearancePaletteService.ClearManual();
        service.SetTheme(light ? BMachine.SDK.ThemeVariantType.Light : BMachine.SDK.ThemeVariantType.Dark);
        await service.SetApplicationStyleAsync("Default", false);
        app.Resources["RadialMenuStyle"] = radialStyle;
        var vm = new RadialMenuViewModel(new FakeDatabase());
        var window = new RadialMenuWindow { DataContext = vm };
        try
        {
            window.Show();
            SettingsSidebarResizeTests.Flush(window);
            var wedge = window.GetVisualDescendants().OfType<PieWedge>().Single(w => w.OuterRadius == 100);
            var surface = window.FindControl<Grid>("RadialSurface")!;
            var hub = window.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("centreHub"));
            var original = (wedge.Opacity, wedge.StrokeThickness, hub.Bounds.Size);
            await service.SetApplicationStyleAsync("Sakuga", false);
            SettingsSidebarResizeTests.Flush(window);
            Assert.Equal(1, wedge.Opacity);
            Assert.Equal(2, wedge.StrokeThickness);
            Assert.Equal(original.Item3, hub.Bounds.Size);
            Assert.Equal(new Size(320, 320), surface.Bounds.Size);
            Assert.Equal(radialStyle, app.Resources["RadialMenuStyle"]);
            Assert.False(wedge.IsHitTestVisible);
            Assert.Equal(44, wedge.InnerRadius);
            Assert.Equal(100, wedge.OuterRadius);
            Assert.Equal(((ISolidColorBrush)app.Resources["AccentColorBrush"]!).Color, ((ISolidColorBrush)wedge.Fill!).Color);
            using var bitmap = new RenderTargetBitmap(new PixelSize(320, 320));
            bitmap.Render(window);
            Assert.Equal(new PixelSize(320, 320), bitmap.PixelSize);
            await service.SetApplicationStyleAsync("Default", false);
            SettingsSidebarResizeTests.Flush(window);
            Assert.Equal(original, (wedge.Opacity, wedge.StrokeThickness, hub.Bounds.Size));
            Assert.Equal(radialStyle, app.Resources["RadialMenuStyle"]);
        }
        finally
        {
            window.Close();
            app.Resources["RadialMenuStyle"] = previous;
            await service.SetApplicationStyleAsync("Default", false);
            AppearancePaletteService.ClearManual();
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async System.Threading.Tasks.Task OuterPanelsKeepPointerBandsLabelsAndManualAccent(bool light)
    {
        using var appData = RadialTestAppData.Create();
        var app = Application.Current!;
        var service = await TestLicensedSakuga.CreateThemeAsync();
        AppearancePaletteService.ClearManual();
        service.SetTheme(light ? BMachine.SDK.ThemeVariantType.Light : BMachine.SDK.ThemeVariantType.Dark);
        await service.SetApplicationStyleAsync("Sakuga", false);
        var vm = new RadialMenuViewModel(new FakeDatabase());
        var window = new RadialMenuWindow { DataContext = vm };
        try
        {
            window.Show();
            vm.VisibleItems.Clear();
            vm.SubmenuItems.Clear();
            var parent = new RadialMenuItem { FullName = "TOOLBOX", ShortName = "TB", Angle = 0, WedgeStartAngle = 337.5, WedgeSweepAngle = 45, X = 82, Y = 10 };
            var member = new RadialMenuItem
            {
                FullName = "FOOTNOTE", ShortName = "FN", Angle = 0,
                WedgeStartAngle = 337.5, WedgeSweepAngle = 45, X = 130, Y = 18
            };
            vm.VisibleItems.Add(parent);
            vm.SubmenuItems.Add(member);
            vm.UpdateHighlight(new Point(160, 32), new Size(320, 320));
            SettingsSidebarResizeTests.Flush(window);
            Assert.True(member.IsHighlighted);
            Assert.False(parent.IsHighlighted);
            Assert.False(vm.IsWedgeVisible);
            var wedges = window.GetVisualDescendants().OfType<PieWedge>().Where(w => w.OuterRadius == 152).ToArray();
            Assert.Equal(2, wedges.Length);
            Assert.All(wedges, w =>
            {
                Assert.Equal(104, w.InnerRadius);
                Assert.Equal(337.5, w.StartAngle);
                Assert.Equal(45, w.SweepAngle);
                Assert.Equal(2, w.StrokeThickness);
                Assert.Equal(1, w.Opacity);
                Assert.False(w.IsHitTestVisible);
            });
            var panel = wedges.Single(w => w.Classes.Contains("radialPanel"));
            Assert.Equal(1, panel.StrokeOpacity);
            var selected = wedges.Single(w => w.Classes.Contains("radialSelection"));
            var label = window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "FN");
            Assert.Equal(((ISolidColorBrush)app.Resources["TextOnPrimaryBrush"]!).Color, ((ISolidColorBrush)label.Foreground!).Color);
            var custom = SolidColorBrush.Parse("#6A32A0");
            AppearancePaletteService.SetManual("AccentColorBrush", custom);
            AppearancePaletteService.Select("classic");
            SettingsSidebarResizeTests.Flush(window);
            Assert.NotEqual(custom.Color, ((ISolidColorBrush)selected.Fill!).Color);
            Assert.Equal(((ISolidColorBrush)app.Resources["AccentColorBrush"]!).Color, ((ISolidColorBrush)selected.Fill!).Color);
            var decoration = window.GetVisualDescendants().OfType<Canvas>().Single(c => c.Classes.Contains("sakugaRegistration"));
            Assert.True(decoration.IsVisible);
            Assert.False(decoration.IsHitTestVisible);
            vm.SubmenuItems.Clear();
            vm.UpdateHighlight(new Point(160, 90), new Size(320, 320));
            SettingsSidebarResizeTests.Flush(window);
            Assert.True(parent.IsHighlighted);
            Assert.True(vm.IsWedgeVisible);
            var glyph = window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "TB");
            Assert.Equal(((ISolidColorBrush)app.Resources["TextOnPrimaryBrush"]!).Color, ((ISolidColorBrush)glyph.Foreground!).Color);
            await service.SetApplicationStyleAsync("Ink", false);
            SettingsSidebarResizeTests.Flush(window);
            Assert.False(decoration.IsVisible);
            Assert.Same(custom, app.Resources["AccentColorBrush"]);
        }
        finally
        {
            window.Close();
            await service.SetApplicationStyleAsync("Default", false);
            AppearancePaletteService.ClearManual();
            AppearancePaletteService.Select("classic");
        }
    }
}
