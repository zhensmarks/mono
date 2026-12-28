using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BMachine.UI.RegressionTests;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.NavigationPixelTests;

public class ToolboxModuleNavigationTests
{
    static void Flush(Window w) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); Dispatcher.UIThread.RunJobs(); }
    static Rect Box(Control c, Visual root) => new Rect(c.Bounds.Size).TransformToAABB(c.TransformToVisual(root)!.Value);

    [AvaloniaTheory]
    [InlineData("Default")] [InlineData("Ink")] [InlineData("Sakuga")]
    public async Task CompiledLauncherOpensEveryModuleWithoutPopupNavigationOrOverlappingArt(string style)
    {
        // Construct the production window only after the caller has isolated all persisted state.
        var data = Environment.GetEnvironmentVariable("BMACHINE_APPDATA_ROOT");
        Assert.False(string.IsNullOrEmpty(data));
        var app = Application.Current!;
        var fluent = app.Styles.OfType<Avalonia.Themes.Fluent.FluentTheme>().Single();
        var semi = new Semi.Avalonia.SemiTheme(); app.Styles.Remove(fluent); app.Styles.Insert(0, semi);
        var nav = new StyleInclude(new Uri("avares://BMachine.UI/")) { Source = new Uri("avares://BMachine.UI/Styles/TrelloNavigation.axaml") };
        var sakuga = new StyleInclude(new Uri("avares://BMachine.UI/")) { Source = new Uri("avares://BMachine.UI/Styles/SakugaControls.axaml") };
        app.Styles.Add(nav); app.Styles.Add(sakuga);
        app.Resources["FontPrimary"] = new FontFamily("avares://BMachine.UI/Assets/Fonts#Inter");
        var theme = await TestLicensedSakuga.CreateThemeAsync(); await theme.SetApplicationStyleAsync(style, false);
        var w = new ToolboxWindow { Width = 1024, Height = 730 };
        try
        {
            w.Show(); Flush(w);
            var vm = Assert.IsType<ToolboxViewModel>(w.DataContext);
            var header = w.FindControl<Grid>("ModuleOverlayHeader")!;
            var back = header.Children.OfType<Button>().Single(b => b.Classes.Contains("breadcrumb"));
            var close = header.Children.OfType<Button>().Single(b => b.Classes.Contains("popupClose"));
            var dataView = w.GetVisualDescendants().OfType<MantraDataView>().Single();
            foreach (var width in new[] { 520d, 760, 1000, 1280 })
            {
                w.Width = width; w.Height = 730; Flush(w);
                var cards = w.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("moduleCard")).ToArray();
                Assert.Equal(4, cards.Length);
                foreach (var card in cards)
                {
                    var art = Assert.Single(card.GetVisualDescendants().OfType<Border>(), b => b.Classes.Contains("moduleArtwork"));
                    var vector = Assert.Single(art.GetVisualDescendants().OfType<LauncherModuleArtwork>());
                    var title = Assert.Single(card.GetVisualDescendants().OfType<TextBlock>(), t => t.Classes.Contains("moduleTitle"));
                    var open = card.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("actionPill") && b.IsEffectivelyVisible);
                    Assert.False(art.IsHitTestVisible);
                    Assert.NotNull(art.Background);
                    Assert.NotNull(vector.Ink);
                    Assert.Equal(Assert.IsType<ToolboxModule>(card.CommandParameter).Icon, vector.Motif);
                    var tile = Box(card, w);
                    var artwork = Box(art, w);
                    Assert.True(tile.Contains(artwork), $"{style}/{width}: card {tile}, artwork {artwork}");
                    Assert.True(tile.Contains(Box(open, w)));
                    Assert.True(Box(open, w).Right + 4 <= artwork.Left);
                    Assert.True(Box(title, w).Right + 4 <= artwork.Left);
                    Assert.InRange(tile.Right - artwork.Right, 4, 14);
                    Assert.InRange(tile.Bottom - artwork.Bottom, 4, 14);
                }
                TabRailPixels.Shot(w, $"toolbox-launcher-{style}-{width}");
                foreach (var card in cards)
                {
                    var target = Assert.IsType<ToolboxModule>(card.CommandParameter).TargetTab;
                    var open = card.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("actionPill") && b.IsEffectivelyVisible);
                    Click(Box(open, w).Center);
                    Assert.True(vm.IsOverlayOpen, $"{style}/{width}: {target} did not open at {Box(open, w).Center}");
                    Assert.Equal(target, vm.CurrentTab);
                    Assert.Equal(target == ToolboxTab.MantraData, dataView.IsEffectivelyVisible);
                    Assert.Empty(header.GetVisualDescendants().OfType<RadioButton>());
                    Assert.True(Box(back, w).Right < Box(close, w).Left);
                    if (target == ToolboxTab.MantraData) TabRailPixels.Shot(w, $"toolbox-data-popup-{style}-{width}", header);
                    Click(Box(back, w).Center);
                    Assert.False(vm.IsOverlayOpen);
                }
            }
            var dataModule = vm.Modules.Single(m => m.TargetTab == ToolboxTab.MantraData);
            var dataCard = w.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("moduleCard") && ReferenceEquals(b.CommandParameter, dataModule));
            Assert.True(dataCard.Focus(NavigationMethod.Tab));
            w.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None); w.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None); Flush(w);
            Assert.True(dataView.IsEffectivelyVisible);
            Click(Box(close, w).Center);
            Assert.False(vm.IsOverlayOpen);
            vm.OpenModule(dataModule); Flush(w);
            dataModule.IsEnabled = false; Flush(w);
            Assert.False(dataCard.IsEnabled); Assert.False(vm.IsOverlayOpen);
            vm.OpenModule(dataModule); Assert.False(vm.IsOverlayOpen);
            dataModule.IsEnabled = true; Flush(w); Assert.True(dataCard.IsEnabled);

            void Click(Point point)
            {
                w.MouseMove(point);
                Flush(w);
                w.MouseDown(point, MouseButton.Left);
                w.MouseUp(point, MouseButton.Left);
                Flush(w);
            }
        }
        finally
        {
            w.Close(); await theme.SetApplicationStyleAsync("Default", false);
            app.Styles.Remove(sakuga); app.Styles.Remove(nav); app.Styles.Remove(semi); app.Styles.Insert(0, fluent);
            app.Resources["FontPrimary"] = new FontFamily("Noto Sans");
        }
    }
}
