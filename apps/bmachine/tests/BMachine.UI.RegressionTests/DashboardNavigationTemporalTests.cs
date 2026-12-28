using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BMachine.UI.Services;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class DashboardNavigationTemporalTests
{
    // Explicit view-only fixture: the production dashboard VM starts network/timers.
    private static DashboardViewModel Model()
    {
        var vm = (DashboardViewModel)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(DashboardViewModel));
        vm.LogItems = new();
        vm.BatchVM = new BatchViewModel(null, null);
        vm.IsBatchVisible = true; vm.IsLockerVisible = true; vm.IsPointVisible = true;
        vm.IsDocTabEnabled = true; vm.IsToneTabEnabled = true;
        return vm;
    }

    [AvaloniaTheory]
    [InlineData(551, 275, 40)]
    [InlineData(880, 480, 48)]
    [InlineData(1200, 800, 52)]
    public void DashboardAndLogTextTabsShareTypographyHeightAndReadableContainedLayout(int width, int height, int tabWidth)
    {
        var vm = Model();
        vm.IsLogPanelOpen = true;
        vm.LogPanelWidth = 280;
        vm.IsMasterTabEnabled = true;
        vm.IsOutputExplorerVisible = true;
        vm.IsToneTabEnabled = false;
        var view = new DashboardView { DataContext = vm };
        foreach (var text in view.GetLogicalDescendants().OfType<TextBlock>()) text.FontFamily = FontFamily.Default;
        var window = new Window { Width = width, Height = height, Content = view };
        window.Styles.Add(new StyleInclude(new Uri("avares://BMachine.UI/")) {
            Source = new Uri("avares://BMachine.UI/Styles/TrelloNavigation.axaml") });
        try
        {
            window.Show();
            SettingsSidebarResizeTests.Flush(window);
            var tabs = view.GetVisualDescendants().OfType<RadioButton>()
                .Where(tab => tab.IsEffectivelyVisible && (tab.Classes.Contains("CompactTab") ||
                    (tab.Classes.Contains("LogPanelTab") && !tab.Classes.Contains("navIconTab")))).ToArray();
            Assert.True(tabs.Count(tab => tab.Classes.Contains("CompactTab")) >= 2);
            Assert.Equal(4, tabs.Count(tab => tab.Classes.Contains("LogPanelTab")));
            var top = tabs[0].TranslatePoint(default, view)!.Value.Y;
            var tabHeight = tabs[0].Bounds.Height;
            var dashboardFont = tabs[0].GetVisualDescendants().OfType<TextBlock>().Single(t => t.Classes.Contains("navLabel")).FontSize;
            foreach (var tab in tabs)
            {
                Assert.Equal(tabHeight, tab.Bounds.Height);
                var label = tab.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Classes.Contains("navLabel"));
                Assert.Equal(dashboardFont, label.FontSize);
                Assert.True(label.Bounds.Width + .5 >= label.TextLayout.Width);
                Assert.True(label.Bounds.Height + .5 >= label.TextLayout.Height);
                var matrix = label.TransformToVisual(tab)!.Value;
                Assert.InRange(matrix.M11, .98, 1.001);
                Assert.InRange(matrix.M22, .98, 1.001);
                Assert.True(new Rect(tab.Bounds.Size).Deflate(2).Inflate(.5).Contains(new Rect(label.Bounds.Size).TransformToAABB(matrix)),
                    $"Complete {label.Text} label must fit its face at {width} DIP.");
                if (tab.Classes.Contains("CompactTab"))
                {
                    Assert.Equal(tabWidth, tab.Bounds.Width);
                    Assert.Equal(top, tab.TranslatePoint(default, view)!.Value.Y, 1);
                }
                else
                {
                    // Sidebar widths follow measured labels, not dashboard's fixed chips.
                    // Narrow bands may use balanced rows, with the first row still aligned.
                    var band = tab.GetVisualAncestors().OfType<PanelNavigationGrid>().Single();
                    Assert.Equal(top, band.TranslatePoint(default, view)!.Value.Y, 1);
                    var local = tab.TranslatePoint(default, band)!.Value;
                    Assert.True(new Rect(band.Bounds.Size).Inflate(.5).Contains(new Rect(local, tab.Bounds.Size)));
                    var row = local.Y / (tabHeight + 4);
                    Assert.InRange(Math.Abs(row - Math.Round(row)), 0, .01);
                }
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(640, UiDensity.Compact)] [InlineData(640, UiDensity.Normal)] [InlineData(640, UiDensity.Comfortable)]
    [InlineData(800, UiDensity.Compact)] [InlineData(800, UiDensity.Normal)] [InlineData(800, UiDensity.Comfortable)]
    [InlineData(1000, UiDensity.Compact)] [InlineData(1000, UiDensity.Normal)] [InlineData(1000, UiDensity.Comfortable)]
    [InlineData(1400, UiDensity.Compact)] [InlineData(1400, UiDensity.Normal)] [InlineData(1400, UiDensity.Comfortable)]
    public async Task ReturningFromSettingsHasStableFirstLayout(double width, UiDensity density)
    {
        UiDensityService.Apply(density);
        var vm = Model();
        var window = new Window { Width = width, Height = 700 };
        window.Styles.Add(new StyleInclude(new Uri("avares://BMachine.UI/")) {
            Source = new Uri("avares://BMachine.UI/Styles/TrelloNavigation.axaml") });
        try
        {
            window.Show();
            foreach (var state in new[] { (false, 280.0, false), (true, 280.0, false), (true, 500.0, false), (true, 500.0, true) })
            {
                vm.IsLogPanelOpen = state.Item1; vm.LogPanelWidth = state.Item2;
                vm.BatchVM.IsBatchFloating = state.Item3;
                vm.BatchVM.IsDocFloating = state.Item3; vm.BatchVM.IsToneFloating = state.Item3;
                for (var navigation = 0; navigation < 2; navigation++)
                {
                    var settings = new SettingsView();
                    foreach (var text in settings.GetLogicalDescendants().OfType<TextBlock>()) text.FontFamily = FontFamily.Default;
                    window.Content = settings;
                    window.UpdateLayout(); Dispatcher.UIThread.RunJobs();
                    var view = new DashboardView { DataContext = vm };
                    foreach (var text in view.GetLogicalDescendants().OfType<TextBlock>()) text.FontFamily = FontFamily.Default;
                    var profile = view.FindControl<Button>("Part_ProfileNavButton")!;
                    var band = view.GetLogicalDescendants().OfType<Border>().First(b => b.Classes.Contains("navBand"));
                    var tabs = view.GetLogicalDescendants().OfType<RadioButton>()
                        .Where(b => b.Classes.Contains("CompactTab") || b.Classes.Contains("LogPanelTab")).ToArray();
                    var tabSamples = new List<Rect[]>();
                    var samples = new List<(Rect Profile, Rect Band, double LogWidth)>();
                    void Sample(object? sender, EventArgs args)
                    {
                        if (view.Bounds.Width > 0 && profile.Bounds.Width > 0)
                        {
                            samples.Add((profile.Bounds, band.Bounds, view.FindControl<Control>("LogPanel")!.Bounds.Width));
                            tabSamples.Add(tabs.Select(t => t.Bounds).ToArray());
                        }
                    }
                    window.LayoutUpdated += Sample;
                    window.Content = view;
                    window.UpdateLayout(); Dispatcher.UIThread.RunJobs();
                    // Pump past the former 100/150ms attachment callbacks; no styles/transitions are stripped.
                    await Task.Delay(220);
                    Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); Sample(null, EventArgs.Empty);
                    window.LayoutUpdated -= Sample;
                    Assert.NotEmpty(samples);
                    var settled = samples[^1];
                    var expectedChip = width < 760 ? 26 : width < 1000 ? 30 : 36;
                    var expectedFont = width < 760 ? 9 : width < 1000 ? 10 : 11;
                    var expectedProfile = width < 760 ? 32 : width < 1000 ? 38 : 46;
                    Assert.Equal(expectedProfile, settled.Profile.Height);
                    Assert.Equal(expectedProfile, settled.Profile.Width);
                    Assert.True(settled.Profile.Height >= expectedChip + 6 && settled.Profile.Width >= expectedChip + 6,
                        $"profile must stay noticeably larger than tabs at width {width}");
                    Assert.False(profile.GetVisualAncestors().Contains(band));
                    Assert.Equal(Avalonia.Layout.HorizontalAlignment.Left, profile.HorizontalAlignment);
                    var profileInView = profile.TranslatePoint(default, view)!.Value;
                    var bandInView = band.TranslatePoint(default, view)!.Value;
                    Assert.InRange(profileInView.X, 8, 40);
                    Assert.True(profileInView.X + settled.Profile.Width < bandInView.X - 8,
                        $"profile must be separated left of the nav group at width {width}");
                    var navTargets = new List<(string Name, Control Target)> { ("profile", profile) };
                    foreach (var tab in tabs.Where(t => t.Classes.Contains("CompactTab") && t.IsVisible))
                    {
                        Assert.Equal(expectedChip, tab.Bounds.Height);
                        Assert.Equal(expectedFont, ((TextBlock)tab.Content!).FontSize);
                        navTargets.Add(((string)((TextBlock)tab.Content!).Text!, tab));
                    }
                    foreach (var (name, target) in navTargets)
                    {
                        foreach (var inset in new[] { new Point(1, 1), new Point(target.Bounds.Width - 1, 1), new Point(1, target.Bounds.Height - 1), new Point(target.Bounds.Width - 1, target.Bounds.Height - 1) })
                        {
                            var point = target.TranslatePoint(inset, window)!.Value;
                            var hit = window.InputHitTest(point) as Visual;
                            Assert.True(hit == target || (hit?.GetVisualAncestors().Contains(target) ?? false),
                                $"{name} must hit at inset {inset} for width {width}, got {hit?.GetType().Name}");
                        }
                    }
                    if (state.Item1)
                        Assert.Equal(Math.Min(state.Item2, Math.Min(600, Math.Max(180, width - 340))), settled.LogWidth);
                    foreach (var sample in samples)
                    {
                        Assert.Equal(settled.Profile, sample.Profile);
                        Assert.Equal(settled.Band, sample.Band);
                        Assert.Equal(settled.LogWidth, sample.LogWidth);
                    }
                    foreach (var sample in tabSamples) Assert.Equal(tabSamples[^1], sample);
                    Assert.Equal(state.Item1, vm.IsLogPanelOpen);
                    Assert.Equal(state.Item2, vm.LogPanelWidth);
                    Assert.Equal(!state.Item3, view.FindControl<RadioButton>("BatchNavTab")!.IsVisible);
                    var sidebar = view.FindControl<LogPanelSidebar>("LogPanel")!;
                    Assert.Equal(!state.Item3, sidebar.FindControl<RadioButton>("DocPanelTab")!.IsVisible);
                    Assert.Equal(!state.Item3, sidebar.FindControl<RadioButton>("TonePanelTab")!.IsVisible);
                    Assert.Equal(state.Item3 ? 0 : 1, sidebar.FindControl<Grid>("PanelTabsGrid")!.ColumnDefinitions[4].Width.Value);
                    Assert.Equal(state.Item3 ? 0 : 1, sidebar.FindControl<Grid>("PanelTabsGrid")!.ColumnDefinitions[5].Width.Value);
                }
            }
        }
        finally { window.Close(); UiDensityService.Apply(UiDensity.Normal); }
    }
}
