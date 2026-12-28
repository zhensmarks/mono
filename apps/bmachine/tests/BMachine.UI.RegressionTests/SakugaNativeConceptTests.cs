using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using BMachine.UI.Controls;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class SakugaNativeConceptTests
{
    private BMachine.UI.Services.ThemeService _theme = null!;
    private async Task Licensed(string motion = "Full", bool enabled = true, bool reduced = false)
    {
        _theme = await TestLicensedSakuga.CreateThemeAsync();
        await _theme.SetApplicationStyleAsync("Sakuga", false);
        Configure(motion, enabled, reduced);
    }
    private async Task Reset()
    {
        await _theme.SetApplicationStyleAsync("Default", false);
        Configure(enabled: false);
    }
    private static void Configure(string motion = "Full", bool enabled = true, bool reduced = false)
    {
        var r = Application.Current!.Resources;
        r["SakugaEnabled"] = enabled; r["SakugaMotion"] = motion; r["SakugaReducedMotion"] = reduced;
    }
    private static SakugaFxHost? Host(Control c) => AdornerLayer.GetAdornerLayer(c)?.Children.OfType<SakugaFxHost>().SingleOrDefault();

    [AvaloniaTheory]
    [InlineData("Off")]
    [InlineData("Full")]
    public async Task ProgressHasDedicatedStaticFaceWithoutChangingNativeRange(string motion)
    {
        await Licensed(motion);
        var progress = new ProgressBar { Minimum = 10, Maximum = 110, Value = 60, Height = 12 };
        var w = new Window { Width = 320, Height = 120, Content = progress };
        try
        {
            w.Show(); SettingsSidebarResizeTests.Flush(w);
            Assert.Contains(progress.GetVisualDescendants(), c => c.GetType().Name == "SakugaProgressFace");
            Assert.Equal(60, progress.Value);
            Assert.Null(Host(progress)); // idle: rendering a half-filled bar is not a milestone
            progress.IsIndeterminate = true; progress.Value = 110;
            Assert.Null(Host(progress)); // unknown duration cannot claim completion
            Configure(enabled: false); SettingsSidebarResizeTests.Flush(w);
            Assert.DoesNotContain(progress.GetVisualDescendants(), c => c.GetType().Name == "SakugaProgressFace");
        }
        finally { w.Close(); await Reset(); }
    }

    [AvaloniaTheory]
    [InlineData("Full", true, false, true)]
    [InlineData("Off", true, false, false)]
    [InlineData("Full", false, false, false)]
    [InlineData("Full", true, true, false)]
    public async Task ActualSliderDragEmitsOriginalShuOnlyWhenAllowed(string motion, bool enabled, bool reduced, bool reacts)
    {
        await Licensed(motion, enabled, reduced);
        var slider = new Slider { Minimum = 0, Maximum = 100, Value = 10, Width = 280, Height = 36 };
        var w = new Window { Width = 400, Height = 120, Content = slider };
        try
        {
            w.Show(); SettingsSidebarResizeTests.Flush(w);
            var thumb = slider.GetVisualDescendants().OfType<Thumb>().First();
            if (enabled)
            {
                Assert.Equal(new Thickness(2), thumb.BorderThickness);
                var trackFaces = slider.GetVisualDescendants().OfType<Border>().Where(b => b.Name == "TrackBackground").ToArray();
                Assert.Equal(2, trackFaces.Length);
                Assert.All(trackFaces, b => Assert.Equal(new Thickness(1), b.BorderThickness));
                Assert.Contains(trackFaces, b => Equals(b.Background, slider.FindResource("AccentColorBrush")));
            }
            var start = thumb.TranslatePoint(new Point(thumb.Bounds.Width / 2, thumb.Bounds.Height / 2), w)!.Value;
            var end = start + new Vector(150, 0);
            w.MouseDown(start, MouseButton.Left); w.MouseMove(end); w.MouseUp(end, MouseButton.Left);
            Assert.True(slider.Value >= 40, $"Value={slider.Value}, start={start}, thumb={thumb.Bounds}, slider={slider.Bounds}; " + string.Join(";", slider.GetVisualDescendants().OfType<Control>().Select(c => $"{c.GetType().Name}#{c.Name}:{c.Bounds}")));
            if (reacts) Assert.Equal("shu", Host(slider)?.LastWord); else Assert.Null(Host(slider));
            slider.Focus(); double before = slider.Value;
            w.KeyPressQwerty(PhysicalKey.ArrowLeft, RawInputModifiers.None); w.KeyReleaseQwerty(PhysicalKey.ArrowLeft, RawInputModifiers.None);
            Assert.True(slider.Value < before);
        }
        finally { w.Close(); await Reset(); }
    }

    [AvaloniaTheory]
    [InlineData("Off")]
    [InlineData("Full")]
    public async Task ActualNativeSelectionsAndToastRetainDedicatedFaces(string motion)
    {
        await Licensed(motion);
        var tree = new TreeView { Items = { new TreeViewItem { Header = "Folder", Items = { new TreeViewItem { Header = "File" } } } } };
        var list = new ListBox { Items = { "One", "Two" } };
        var toast = new BMachine.UI.Views.Controls.InAppToast { IsVisible = true, Message = "Failure is still failure" };
        var w = new Window { Width = 480, Height = 400, Content = new StackPanel { Children = { tree, list, toast } } };
        try
        {
            w.Show(); SettingsSidebarResizeTests.Flush(w);
            var folder = (TreeViewItem)tree.Items[0]!; folder.IsExpanded = true; folder.IsSelected = true;
            list.SelectedIndex = 1; SettingsSidebarResizeTests.Flush(w);
            var selected = list.GetVisualDescendants().OfType<ListBoxItem>().Single(i => i.IsSelected);
            string Dump(Control c) => $"root={c.GetType().Name} children=" + string.Join(";", c.GetVisualDescendants().OfType<Control>().Select(b => $"{b.GetType().Name}#{b.Name}:{b.Bounds}"));
            Assert.True(folder.GetVisualDescendants().OfType<Border>().Any(b => b.BorderThickness == new Thickness(2, 0, 0, 1)), Dump(folder));
            Assert.True(selected.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ContentPresenter>().Any(b => b.BorderThickness == new Thickness(2, 0, 0, 1)), Dump(selected));
            var face = toast.FindControl<Border>("ToastBorder")!;
            Assert.Equal((CornerRadius)toast.FindResource("RadiusSm")!, face.CornerRadius);
            Assert.Equal("Failure is still failure", toast.Message);
            Assert.True(folder.IsExpanded); Assert.Equal(1, list.SelectedIndex);
        }
        finally { w.Close(); await Reset(); }
    }

    [AvaloniaTheory]
    [InlineData("Off")]
    [InlineData("Full")]
    public async Task ProductionLoadingAndToastUseRealMilestonesAndOriginalWords(string motion)
    {
        await Licensed(motion);
        var loading = new BMachine.UI.Views.Controls.LoadingOverlay();
        var toast = new BMachine.UI.Views.Controls.InAppToast();
        var w = new Window { Width = 480, Height = 400, Content = new StackPanel { Children = { loading, toast } } };
        try
        {
            loading.Show("Work", "Starting", true, false);
            w.Show(); SettingsSidebarResizeTests.Flush(w);
            var spinner = loading.GetVisualDescendants().OfType<Border>().Single(b => b.RenderTransform is Avalonia.Media.RotateTransform);
            Assert.True(BMachine.UI.Services.ApplicationAppearance.GetSakugaActive(spinner));
            var progress = loading.GetVisualDescendants().OfType<ProgressBar>().Single();
            Assert.Contains(progress.GetVisualDescendants(), c => c is SakugaProgressFace);
            loading.UpdateProgress(50, "Half"); SettingsSidebarResizeTests.Flush(w);
            Assert.Equal(50, progress.Value);
            if (motion == "Full") Assert.Equal("gogo", Host(progress)?.LastWord); else Assert.Null(Host(progress));
            if (Host(progress) is { } first) AdornerLayer.GetAdornerLayer(progress)!.Children.Remove(first);
            loading.UpdateProgress(100); SettingsSidebarResizeTests.Flush(w);
            if (motion == "Full") Assert.Equal("don", Host(progress)?.LastWord); else Assert.Null(Host(progress));
            Assert.True(loading.IsLoading); // reaching 100 is NOT business completion or Hide()
            if (Host(progress) is { } complete) AdornerLayer.GetAdornerLayer(progress)!.Children.Remove(complete);
            var shown = toast.ShowAsync("Actual error", BMachine.UI.Views.Controls.ToastType.Error, 1000);
            SettingsSidebarResizeTests.Flush(w);
            Assert.True(toast.IsVisible); Assert.Equal("Actual error", toast.Message);
            if (motion == "Full") Assert.Equal("zuza", Host(toast)?.LastWord); else Assert.Null(Host(toast));
            Assert.Contains("Error", toast.FindControl<Border>("ToastBorder")!.Classes);
            await shown; Assert.False(toast.IsVisible);
            loading.Hide(); Assert.False(loading.IsLoading);
        }
        finally { w.Close(); await Reset(); }
    }

    [AvaloniaFact]
    public async Task CopyAdapterPreservesNativeCommandAndUsesKashaNotGenericClickWord()
    {
        await Licensed(); int calls = 0;
        var button = new Button { Content = "Copy name", Classes = { "iconBtn", "sakugaNativeCopy" }, Command = new CommunityToolkit.Mvvm.Input.RelayCommand(() => calls++) };
        var w = new Window { Width = 300, Height = 100, Content = button };
        try
        {
            w.Show(); SettingsSidebarResizeTests.Flush(w); button.Focus();
            w.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None); w.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None);
            Assert.Equal(1, calls); Assert.Equal("kasha", Host(button)?.LastWord);
        }
        finally { w.Close(); await Reset(); }
    }

    [AvaloniaFact]
    public async Task SliderProgrammaticChangesAreSilentAndTabsDoNotInventLettering()
    {
        await Licensed();
        var slider = new Slider { Maximum = 100, Value = 0 };
        var tabs = new TabControl { Items = { new TabItem { Header = "A" }, new TabItem { Header = "B" } }, SelectedIndex = 0 };
        var w = new Window { Width = 400, Height = 240, Content = new StackPanel { Children = { slider, tabs } } };
        try
        {
            w.Show(); SettingsSidebarResizeTests.Flush(w);
            slider.Value = 80;
            Assert.Null(Host(slider));
            tabs.SelectedIndex = 1;
            Assert.Equal(1, tabs.SelectedIndex);
            var selectedHeader = tabs.GetVisualDescendants().OfType<TabItem>().Single(t => t.IsSelected);
            Assert.Contains(selectedHeader.GetVisualDescendants().OfType<Border>(), b => b.BorderThickness == new Thickness(2, 2, 2, 0));
            Assert.Null(Host(tabs)); // original tabs/tabs.js has no sfx call
            var layer = AdornerLayer.GetAdornerLayer(tabs)!;
            var landing = Assert.Single(layer.Children.OfType<SakugaNativeFeedback>());
            Assert.False(landing.IsHitTestVisible);
            await Task.Delay(360);
            typeof(SakugaNativeFeedback).GetMethod("Tick", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(landing, null);
            Assert.Empty(layer.Children.OfType<SakugaNativeFeedback>());
            Configure("Off"); tabs.SelectedIndex = 0;
            Assert.Empty(layer.Children.OfType<SakugaNativeFeedback>());
        }
        finally { w.Close(); await Reset(); }
    }
}
