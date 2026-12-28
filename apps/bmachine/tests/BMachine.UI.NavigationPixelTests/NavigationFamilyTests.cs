using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BMachine.UI.RegressionTests;
using BMachine.UI.Controls;
using Avalonia.Headless;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.NavigationPixelTests;

public class NavigationFamilyTests
{
    static Color Paint(IBrush? b) => Assert.IsAssignableFrom<ISolidColorBrush>(b).Color;
    static void Flush(Window w) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); Dispatcher.UIThread.RunJobs(); }

    [AvaloniaTheory]
    [InlineData(false)] [InlineData(true)]
    public async Task CompiledWorkbookSheetAndRadialNavigationPartsAreScoped(bool light)
    {
        var app = Application.Current!;
        var styles = new StyleInclude(new Uri("avares://BMachine.UI/")) { Source = new Uri("avares://BMachine.UI/Styles/SakugaControls.axaml") }; app.Styles.Add(styles);
        var theme = await TestLicensedSakuga.CreateThemeAsync(); await theme.SetApplicationStyleAsync("Sakuga", false);
        theme.SetTheme(light ? BMachine.SDK.ThemeVariantType.Light : BMachine.SDK.ThemeVariantType.Dark);
        var view = new MantraDataView();
        var sheets = view.GetLogicalDescendants().OfType<ListBox>().Single(l => l.Classes.Contains("SheetTabs"));
        sheets.ItemsSource = new[] { "Sheet One", "Sheet Two" }; sheets.SelectedIndex = 0;
        var w = new Window { Width = 900, Height = 700, Content = view };
        var radial = new RadialMenuWindow();
        try
        {
            w.Show(); Flush(w);
            foreach (var a in sheets.GetVisualAncestors().OfType<Control>()) a.IsVisible = true;
            sheets.IsVisible = true; Flush(w);
            var item = Assert.IsType<ListBoxItem>(sheets.ContainerFromIndex(0));
            var face = item.GetVisualDescendants().OfType<ContentPresenter>().Single(c => c.Name == "PART_ContentPresenter");
            Assert.Equal(new Thickness(1), face.BorderThickness);
            Assert.Equal((byte)0, Paint(face.BorderBrush).A);
            var rail = item.GetVisualAncestors().OfType<SakugaTabStack>().Single();
            var second = Assert.IsType<ListBoxItem>(sheets.ContainerFromIndex(1));
            TabRailPixels.Check(w, rail, item, item, second);
            TabRailPixels.Shot(w, $"sheet-rail-{light}", rail);
            // Compile-owned radial DataTemplate and Window.Styles, synthetic inert item.
            var template = Assert.IsAssignableFrom<Avalonia.Controls.Templates.IDataTemplate>(radial.FindResource("RadialItemTemplate"));
            var content = template.Build(new BMachine.UI.Models.RadialMenuItem { IsNavigation = true, NavigationType = "back", ShortName = "Back" })!;
            content.DataContext = new BMachine.UI.Models.RadialMenuItem { IsNavigation = true, NavigationType = "back", ShortName = "Back" };
            var grid = new Grid { Classes = { "radialSurface" }, Children = { content } };
            BMachine.UI.Services.ApplicationAppearance.SetSakugaActive(grid, true); radial.Content = grid;
            radial.Show(); Flush(radial);
            var nav = content.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("NavButton"));
            var bg = nav.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PART_Bg");
            Assert.Equal(new Thickness(1), bg.BorderThickness); Assert.Equal((byte)0, Paint(bg.BorderBrush).A);
            Assert.False(nav.IsHitTestVisible); // Visual change must not turn the radial hit proxy into another input owner.
            nav.Focus(NavigationMethod.Tab); Flush(radial);
            Assert.Equal(Paint((IBrush)app.FindResource("AccentColorBrush")!), Paint(bg.BorderBrush));
        }
        finally { radial.Close(); w.Close(); await theme.SetApplicationStyleAsync("Default", false); app.Styles.Remove(styles); }
    }

    [AvaloniaTheory]
    [InlineData(false)] [InlineData(true)]
    public async Task NativeTabsAndCompiledExplorerPageTabsUseAttachedPaperRail(bool light)
    {
        var app = Application.Current!;
        var fluent = app.Styles.OfType<Avalonia.Themes.Fluent.FluentTheme>().Single(); var semi = new Semi.Avalonia.SemiTheme();
        app.Styles.Remove(fluent); app.Styles.Insert(0, semi);
        var styles = new StyleInclude(new Uri("avares://BMachine.UI/")) { Source = new Uri("avares://BMachine.UI/Styles/SakugaControls.axaml") }; app.Styles.Add(styles);
        var theme = await TestLicensedSakuga.CreateThemeAsync(); await theme.SetApplicationStyleAsync("Sakuga", false);
        theme.SetTheme(light ? BMachine.SDK.ThemeVariantType.Light : BMachine.SDK.ThemeVariantType.Dark);
        var tabs = new TabControl { Items = { new TabItem { Header = "First", Content = "One" }, new TabItem { Header = "Second", Content = "Two" } }, SelectedIndex = 0 };
        var w = new Window { Width = 420, Height = 240, Content = tabs };
        var explorer = new ExplorerSettingsWindow();
        try
        {
            w.Show(); Flush(w);
            var selected = (TabItem)tabs.Items[0]!;
            // Assert the actual Semi native part exists, not a control-level setter alone.
            var parts = selected.GetVisualDescendants().OfType<Border>().ToArray();
            var face = Assert.Single(parts, b => b.Name == "PART_LayoutRoot");
            Assert.Equal((byte)0, Paint(face.BorderBrush).A);
            Assert.Equal(new Thickness(1), face.BorderThickness);
            Assert.Equal(0d, selected.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PART_SelectedPipe").Opacity);
            Assert.Equal(0d, tabs.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PART_BorderSeparator").Opacity);
            var nativeRail = selected.GetVisualAncestors().OfType<SakugaTabStack>().Single();
            var nativeHeaders = tabs.Items.OfType<TabItem>().ToArray();
            TabRailPixels.Check(w, nativeRail, selected, nativeHeaders);
            selected.Focus(NavigationMethod.Tab); Flush(w);
            Assert.Equal(SakugaTabCue.Focus, SakugaTabChrome.GetCue(selected));
            w.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
            w.KeyReleaseQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None); Flush(w);
            Assert.Equal(1, tabs.SelectedIndex);
            w.FocusManager!.ClearFocus(); Flush(w);
            TabRailPixels.Check(w, nativeRail, nativeHeaders[1], nativeHeaders);
            TabRailPixels.Shot(w, $"native-rail-{light}", nativeRail);
            explorer.Show(); Flush(explorer);
            var pageTabs = explorer.GetVisualDescendants().OfType<RadioButton>().Where(t => t.GroupName == "ExplorerSettingsTabs").ToArray(); Assert.Equal(2, pageTabs.Length);
            foreach (var t in pageTabs)
            {
                t.IsChecked = true; Flush(explorer);
                var frame = Assert.Single(t.GetVisualDescendants().OfType<Border>());
                Assert.Equal((byte)0, Paint(frame.BorderBrush).A);
                Assert.Equal((byte)0, Paint(frame.Background).A);
                Assert.Equal(TabRailPixels.Resource("SakugaInkBrush"), Paint(t.Foreground));
                var rail = t.GetVisualAncestors().OfType<SakugaTabRail>().Single();
                explorer.FocusManager!.ClearFocus(); Flush(explorer);
                TabRailPixels.Check(explorer, rail, t, pageTabs);
                TabRailPixels.Shot(explorer, $"explorer-rail-{light}-{Array.IndexOf(pageTabs, t)}", rail);
                t.Focus(NavigationMethod.Tab); Flush(explorer);
                Assert.Equal(SakugaTabCue.Focus, SakugaTabChrome.GetCue(t));
            }
            var dir = Environment.GetEnvironmentVariable("BMACHINE_NAV_EVIDENCE");
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
                foreach (var (window, name) in new[] { (w, "native-tabs"), (explorer, "explorer-page-tabs") })
                { using var image = new RenderTargetBitmap(new PixelSize((int)window.Bounds.Width, (int)window.Bounds.Height)); image.Render(window); image.Save(Path.Combine(dir, $"{name}-{light}.png")); }
            }
        }
        finally { explorer.Close(); w.Close(); await theme.SetApplicationStyleAsync("Default", false); app.Styles.Remove(styles); app.Styles.Remove(semi); app.Styles.Insert(0, fluent); }
    }
}
