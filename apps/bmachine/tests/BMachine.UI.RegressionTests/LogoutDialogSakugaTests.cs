using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.VisualTree;
using BMachine.App.Views;
using BMachine.UI.Controls;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class LogoutDialogSakugaTests
{
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ProductionLogoutUsesPrimaryAndSecondaryFacesWithoutChangingCompactGeometry(bool reduced)
    {
        var theme = await TestLicensedSakuga.CreateThemeAsync();
        await theme.SetApplicationStyleAsync("Default", false);
        var vm = (BMachine.App.ViewModels.MainWindowViewModel)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(BMachine.App.ViewModels.MainWindowViewModel));
        vm.IsExitConfirmOpen = true;
        var window = new MainWindow { Width = 520, Height = 240, DataContext = vm };
        var productionControls = new Avalonia.Markup.Xaml.Styling.StyleInclude(new Uri("avares://BMachine.UI/")) { Source = new Uri("avares://BMachine.UI/Styles/SakugaControls.axaml") };
        Application.Current!.Styles.Add(productionControls);
        try
        {
            window.Show(); SettingsSidebarResizeTests.Flush(window);
            var surface = window.FindControl<Border>("LogoutDialogSurface")!;
            var buttons = surface.GetVisualDescendants().OfType<Button>().ToArray();
            // Palette transitions are unrelated to settled-face/layout assertions.
            foreach (var button in buttons) button.Transitions = null;
            var original = buttons.Select(b => b.Bounds).ToArray();
            var originalFace = buttons.Select(Face).Select(f => (f.Background, f.BorderBrush, f.BorderThickness, f.CornerRadius)).ToArray();
            await theme.SetApplicationStyleAsync("Sakuga", false);
            Application.Current!.Resources["SakugaReducedMotion"] = reduced;
            SettingsSidebarResizeTests.Flush(window);
            Assert.Equal("Overlay", SakugaSurfaceArt.GetKind(surface));
            Assert.IsType<DrawingBrush>(surface.Background);
            foreach (var b in buttons)
            {
                var isExitAction = ReferenceEquals(b.Command, vm.ConfirmExitCommand);
                Assert.DoesNotContain("Clear", b.Classes);
                Assert.Contains(isExitAction ? "primary" : "secondary", b.Classes);
                Assert.True(SakugaControlBeat.GetEnabled(b));
                Assert.Equal(FontWeight.ExtraBold, ((TextBlock)b.Content!).FontWeight);
                Assert.Equal(28, b.Height);
                Assert.Equal(new Thickness(6, 2), b.Padding);
                var face = Face(b);
                Assert.Equal(b.FindResource("SakugaPaperBrush"), face.Background);
                Assert.Equal(b.FindResource("SakugaInkBrush"), b.Foreground);
                Assert.Equal(new CornerRadius(6), face.CornerRadius);
                Assert.True(face.BoxShadow.Count > 0);
                Assert.Equal(b.FindResource(isExitAction ? "ButtonDangerBorderBrush" : "SakugaShadowBrush"), face.BorderBrush);
            }
            Assert.Equal(original, buttons.Select(b => b.Bounds).ToArray());
            await theme.SetApplicationStyleAsync("Ink", false);
            SettingsSidebarResizeTests.Flush(window);
            Assert.Equal(original, buttons.Select(b => b.Bounds).ToArray());
            Assert.Null(SakugaSurfaceArt.GetKind(surface));
            await theme.SetApplicationStyleAsync("Default", false);
            SettingsSidebarResizeTests.Flush(window);
            Assert.Equal(originalFace, buttons.Select(Face).Select(f => (f.Background, f.BorderBrush, f.BorderThickness, f.CornerRadius)).ToArray());
        }
        finally
        {
            window.Close();
            Application.Current!.Styles.Remove(productionControls);
            await theme.SetApplicationStyleAsync("Default", false);
            Application.Current!.Resources["SakugaReducedMotion"] = false;
        }
    }

    private static ContentPresenter Face(Button button) => button.GetVisualDescendants().OfType<ContentPresenter>().Single(p => p.Name == "PART_ContentPresenter");
}
