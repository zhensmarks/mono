using System.Diagnostics;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BMachine.UI.Controls;
using BMachine.UI.RegressionTests;
using BMachine.UI.Services;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.NavigationPixelTests;

public class TabRailBehaviorTests
{
    [AvaloniaFact]
    public async Task CompactLogPanelKeepsExplorerLogMasterAndDocOnOneRow()
    {
        await WithSakuga((window, _) =>
        {
            var sidebar = new LogPanelSidebar();
            window.Content = sidebar;
            window.Width = 220;
            window.Show(); Flush(window);
            var grid = sidebar.FindControl<Grid>("PanelTabsGrid")!;
            var tabs = grid.Children.OfType<RadioButton>().OrderBy(Grid.GetColumn).ToArray();
            for (var i = 0; i < tabs.Length; i++) tabs[i].IsVisible = i < 4;
            Flush(window);
            var visible = tabs.Take(4).ToArray();
            Assert.Equal(new[] { "LOG", "MASTER", "DOC" }, visible.Skip(1).Select(t =>
                t.GetVisualDescendants().OfType<TextBlock>().Single(label => label.Classes.Contains("navLabel")).Text));
            Assert.Single(visible.Select(t => TabRailPixels.Bounds(t, window).Top).Distinct());
            Assert.Null(sidebar.FindControl<Border>("ExplorerLogSeparator"));
            var bounds = visible.Select(t => TabRailPixels.Bounds(t, window)).ToArray();
            for (var i = 1; i < bounds.Length; i++)
                Assert.InRange(bounds[i].Left - bounds[i - 1].Right, 1.5, 2.5);
            for (var i = 1; i < bounds.Length; i++)
                Assert.InRange(bounds[i].Width, bounds[0].Width - 1.1, bounds[0].Width + 1.1);
            tabs[1].IsChecked = true; Flush(window);
            var rail = grid.GetVisualAncestors().OfType<Border>().Single(b => b.Classes.Contains("outlinedNavigation"));
            TabRailPixels.Shot(window, "log-compact-220", rail);
            return Task.CompletedTask;
        }, light: false);
    }

    [AvaloniaTheory]
    [InlineData(false)] [InlineData(true)]
    public async Task WrappedLogPanelKeepsDistinctOutlinesAndImmediateKeyboardSelection(bool light)
    {
        await WithSakuga(async (window, app) =>
        {
            app.Resources["SakugaMotion"] = "Full";
            app.Resources["SakugaReducedMotion"] = false;
            var sidebar = new LogPanelSidebar();
            window.Content = sidebar; window.Width = 180;
            window.Show(); Flush(window);
            var grid = sidebar.FindControl<Grid>("PanelTabsGrid")!;
            var tabs = grid.Children.OfType<RadioButton>().ToArray();
            foreach (var tab in tabs) tab.IsVisible = true;
            Flush(window);
            var rail = grid.GetVisualAncestors().OfType<Border>().Single(b => b.Classes.Contains("outlinedNavigation"));
            var rows = tabs.GroupBy(t => TabRailPixels.Bounds(t, window).Top).Select(group => group.ToArray()).ToArray();
            Assert.Equal(2, rows.Length);
            foreach (var row in rows)
            {
                var selected = row[^1];
                selected.IsChecked = true; Flush(window);
                Assert.True(selected.IsChecked);
                Assert.Empty(RailTicks()); // Fill cannot pass through the inter-row gap.
                TabRailPixels.Shot(window, $"wrapped-log-{light}-selected-row-{Array.IndexOf(rows, row) + 1}", rail);
                TabRailPixels.CheckOutlined(window, rail, selected, tabs, compositor: true);
            }
            var top = TabRailPixels.Bounds(rows[0][0], window);
            var bottom = TabRailPixels.Bounds(rows[1][0], window);
            Assert.Equal(4, bottom.Top - top.Bottom, 1);
            window.Width = 420; Flush(window);
            Assert.Single(tabs.Select(t => TabRailPixels.Bounds(t, window).Top).Distinct());
            TabRailPixels.CheckOutlined(window, rail, tabs[^1], tabs);
            Assert.True(tabs[^1].Focus(NavigationMethod.Tab)); Flush(window);
            var face = tabs[^1].GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PART_Root");
            var inner = tabs[^1].GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PART_Inner");
            Assert.Null(tabs[^1].FocusAdorner);
            Assert.Equal(new Thickness(0), face.BorderThickness);
            Assert.Equal(TabRailPixels.Resource("AccentSubtleHoverBrush"), ((ISolidColorBrush)inner.Background!).Color);
            Assert.Equal(TabRailPixels.Resource("AccentColorBrush"), ((ISolidColorBrush)inner.BorderBrush!).Color);
            Assert.Equal(1, tabs[^1].GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PART_Indicator").Opacity);
            tabs[^1].IsChecked = false;
            window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None);
            Flush(window);
            Assert.True(tabs[^1].IsChecked);
            TabRailPixels.Shot(window, $"wide-log-{light}-selected-and-focused", rail);
            var hitboxes = tabs.Select(t => TabRailPixels.Bounds(t, window)).ToArray();
            var labels = grid.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("navLabel")).ToArray();
            var labelPositions = labels.Select(t => t.TransformToVisual(window)).ToArray();
            tabs[0].IsChecked = true; Flush(window);
            Assert.True(tabs[0].IsChecked);
            Assert.Same(tabs[^1], window.FocusManager!.GetFocusedElement());
            Assert.Equal(hitboxes, tabs.Select(t => TabRailPixels.Bounds(t, window)).ToArray());
            Assert.Equal(labelPositions, labels.Select(t => t.TransformToVisual(window)).ToArray());
            Assert.Empty(RailTicks());
            window.FocusManager.ClearFocus(); Flush(window);
            TabRailPixels.CheckOutlined(window, rail, tabs[0], tabs, compositor: true);
            app.Resources["SakugaReducedMotion"] = true;
            tabs[2].IsChecked = true; Flush(window);
            Assert.Empty(RailTicks());
            TabRailPixels.CheckOutlined(window, rail, tabs[2], tabs, compositor: true);
            await Task.CompletedTask;
        }, light);
    }

    [AvaloniaFact]
    public async Task NativeRailSlidesOnlyOnSelectionAndSettlesOrCancelsWithinItsHeader()
    {
        await WithSakuga(async (window, app) =>
        {
            app.Resources["SakugaMotion"] = "Full";
            app.Resources["SakugaReducedMotion"] = false;
            var headers = new[] { new TabItem { Header = "First", Content = "Panel" }, new TabItem { Header = "Middle", Content = "Panel" }, new TabItem { Header = "Last", Content = "Panel" } };
            var tabs = new TabControl { ItemsSource = headers, SelectedIndex = 0 };
            window.Content = tabs; window.Show(); Flush(window);
            var rail = headers[0].GetVisualAncestors().OfType<SakugaTabStack>().Single();
            var originalBounds = headers.Select(t => t.Bounds).ToArray();
            Assert.Empty(RailTicks());
            using var before = TabRailPixels.Raster(window);
            tabs.SelectedIndex = 2; Flush(window);
            Assert.True(headers[2].IsSelected);
            Assert.False(SakugaTravel.GetSelected(headers[2]));
            Assert.False(SakugaNativeFeedback.GetEnabled(tabs));
            Assert.Equal(originalBounds, headers.Select(t => t.Bounds).ToArray());
            if (!SakugaMotionPolicy.IsReduced(false))
            {
                var tick = Assert.Single(RailTicks());
                var clock = tick.Target!.GetType().GetField("_start", BindingFlags.Instance | BindingFlags.NonPublic)!;
                // Advance the real production Tick to a known in-flight phase, without relying on host FPS.
                clock.SetValue(tick.Target, Stopwatch.GetTimestamp() - Stopwatch.Frequency / 16);
                tick();
                using var moving = TabRailPixels.Raster(window);
                var region = TabRailPixels.Bounds(rail, window);
                int changed = 0;
                for (int y = 0; y < before.Height; y++)
                for (int x = 0; x < before.Width; x++)
                    if (before.GetPixel(x, y) != moving.GetPixel(x, y))
                    {
                        Assert.True(region.Contains(new Point(x + .5, y + .5)), $"Motion spilled into native content at {x},{y}.");
                        changed++;
                    }
                Assert.True(changed > 40);
                TabRailPixels.Shot(window, "native-rail-motion-in-flight", rail);
                await Task.Delay(250);
                foreach (var callback in RailTicks()) callback();
                Assert.Empty(RailTicks());
                TabRailPixels.Check(window, rail, headers[2], headers);
                TabRailPixels.Shot(window, "native-rail-motion-settled", rail);

                tabs.SelectedIndex = 1; Flush(window);
                Assert.Single(RailTicks());
                app.Resources["SakugaReducedMotion"] = true;
                foreach (var callback in RailTicks()) callback();
                Assert.Empty(RailTicks());
                TabRailPixels.Check(window, rail, headers[1], headers);
                app.Resources["SakugaReducedMotion"] = false;
                tabs.SelectedIndex = 2; Flush(window);
                Assert.Single(RailTicks());
                window.Content = null; Flush(window);
                Assert.Empty(RailTicks());
                window.Content = tabs; Flush(window);
                Assert.Empty(RailTicks());
                rail = headers[0].GetVisualAncestors().OfType<SakugaTabStack>().Single();
                tabs.SelectedIndex = 1; Flush(window);
                Assert.Single(RailTicks());
                app.Resources["SakugaEnabled"] = false; Flush(window);
                Assert.Empty(RailTicks());
                Assert.Equal(1, tabs.SelectedIndex);
                Assert.True(headers[1].IsSelected);
                Assert.Same(rail, headers[1].GetVisualAncestors().OfType<SakugaTabStack>().Single());
                app.Resources["SakugaEnabled"] = true; Flush(window);
                Assert.Empty(RailTicks());
                Assert.Equal(1, tabs.SelectedIndex);
                Assert.Same(rail, headers[1].GetVisualAncestors().OfType<SakugaTabStack>().Single());
            }
            else Assert.Empty(RailTicks()); // Honor system animation policy without changing OS preferences.

            app.Resources["SakugaReducedMotion"] = true;
            tabs.SelectedIndex = 0; Flush(window);
            Assert.Empty(RailTicks());
            TabRailPixels.Check(window, rail, headers[0], headers);
            app.Resources["SakugaReducedMotion"] = false; app.Resources["SakugaMotion"] = "Off";
            tabs.SelectedIndex = 2; Flush(window);
            Assert.Empty(RailTicks());
            TabRailPixels.Check(window, rail, headers[2], headers);
        });
    }

    private static Action[] RailTicks()
    {
        var scheduler = typeof(SakugaTabRail).Assembly.GetType("BMachine.UI.Controls.SakugaScheduler")!;
        var active = (HashSet<Action>)scheduler.GetField("Active", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        return active.Where(x => x.Target?.GetType().Name == "TabRailPaint").ToArray();
    }

    private static void Flush(Window window)
    {
        Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Dispatcher.UIThread.RunJobs();
    }

    private static async Task WithSakuga(Func<Window, Application, Task> run, bool light = false)
    {
        var app = Application.Current!;
        var fluent = app.Styles.OfType<Avalonia.Themes.Fluent.FluentTheme>().Single();
        var semi = new Semi.Avalonia.SemiTheme(); app.Styles.Remove(fluent); app.Styles.Insert(0, semi);
        var nav = Include("TrelloNavigation"); var controls = Include("SakugaControls");
        app.Styles.Add(nav); app.Styles.Add(controls);
        var theme = await TestLicensedSakuga.CreateThemeAsync();
        await theme.SetApplicationStyleAsync("Sakuga", false);
        theme.SetTheme(light ? BMachine.SDK.ThemeVariantType.Light : BMachine.SDK.ThemeVariantType.Dark);
        var oldFont = app.Resources["FontPrimary"];
        var oldMotion = app.Resources["SakugaMotion"]; var oldReduction = app.Resources["SakugaReducedMotion"];
        app.Resources["FontPrimary"] = new FontFamily("avares://BMachine.UI/Assets/Fonts#Inter");
        var window = new Window { Width = 420, Height = 160 };
        try { await run(window, app); }
        finally
        {
            window.Close(); await theme.SetApplicationStyleAsync("Default", false);
            app.Resources["FontPrimary"] = oldFont; app.Resources["SakugaMotion"] = oldMotion; app.Resources["SakugaReducedMotion"] = oldReduction;
            app.Styles.Remove(controls); app.Styles.Remove(nav); app.Styles.Remove(semi); app.Styles.Insert(0, fluent);
        }
    }

    private static StyleInclude Include(string name) => new(new Uri("avares://BMachine.UI/")) { Source = new Uri($"avares://BMachine.UI/Styles/{name}.axaml") };
}
