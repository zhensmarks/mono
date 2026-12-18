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
