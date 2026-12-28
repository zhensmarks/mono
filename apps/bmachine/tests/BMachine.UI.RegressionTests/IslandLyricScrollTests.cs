using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using BMachine.UI.Controls;
using BMachine.UI.Services;
using BMachine.UI.ViewModels;
using Xunit;

namespace BMachine.UI.RegressionTests;

public sealed class IslandLyricScrollTests
{
    [AvaloniaFact]
    public void ActiveLyricLineCentersInLyricViewportAndClampsAtBothEnds()
    {
        var vm = new DynamicIslandViewModel
        {
            IsExpanded = true, ShowDailyTools = true, DailyPage = "media", LyricsOnly = true
        };
        vm.Track = new IslandTrack("t", "T", "A", TimeSpan.Zero, TimeSpan.FromMinutes(3),
            true, true, true, true, true);
        var lyrics = string.Join("\n", Enumerable.Range(1, 30).Select(i =>
            $"[{TimeSpan.FromSeconds((i - 1) * 4):mm\\:ss\\.ff}]L{i:00}"));
        Assert.True(vm.ImportLyrics(lyrics));
        Assert.Equal(30, vm.LyricLines.Count);

        var surface = new DynamicIslandSurface { DataContext = vm };
        var window = new Window { Content = surface, Width = vm.ExpandedWidth, Height = vm.ExpandedHeight };
        try
        {
            window.Show();
            Settle(window);
            var scroll = surface.FindControl<ScrollViewer>("Part_LyricScroll")!;
            var list = surface.FindControl<ItemsControl>("Part_LyricList")!;
            Assert.NotNull(scroll);
            Assert.NotNull(list);
            Assert.True(scroll.Viewport.Height > 0, $"Lyric viewport must be measured: {scroll.Viewport}");
            Assert.True(scroll.Extent.Height > scroll.Viewport.Height,
                $"Lyric list must overflow the viewport: extent={scroll.Extent}, viewport={scroll.Viewport}");

            // First line: clamped at list start, active line stays at the top (offset 0).
            Assert.Equal(0, vm.LyricActiveIndex);
            Assert.Equal(0d, scroll.Offset.Y, 3);

            // Middle line (line 15 at 00:56): active line sits at the vertical center of the viewport.
            vm.Track = vm.Track with { Position = TimeSpan.FromSeconds(56) };
            Settle(window);
            Assert.Equal(14, vm.LyricActiveIndex);
            var container = list.ContainerFromIndex(vm.LyricActiveIndex) as Control;
            Assert.NotNull(container);
            var active = container!;
            Assert.True(active.Bounds.Height > 0, $"Active lyric container must be measured: {active.Bounds}");
            var activeTop = active.TranslatePoint(new Point(0, 0), list)!.Value.Y;
            var middleMax = scroll.Extent.Height - scroll.Viewport.Height;
            var expected = Math.Clamp(activeTop + active.Bounds.Height / 2 - scroll.Viewport.Height / 2,
                0, middleMax);
            Assert.InRange(scroll.Offset.Y, expected - 2, expected + 2);
            Assert.True(scroll.Offset.Y > 0, $"Middle line must scroll down: offset={scroll.Offset.Y}");
            Assert.True(scroll.Offset.Y < middleMax, $"Middle line must stay below the end clamp: offset={scroll.Offset.Y}, max={middleMax}");

            // Last line (line 30 at 01:56): clamped at list end, offset equals extent - viewport.
            vm.Track = vm.Track with { Position = TimeSpan.FromSeconds(116) };
            Settle(window);
            Assert.Equal(29, vm.LyricActiveIndex);
            var endMax = scroll.Extent.Height - scroll.Viewport.Height;
            Assert.True(endMax > 0, $"Lyric list must overflow at the end: extent={scroll.Extent}, viewport={scroll.Viewport}");
            Assert.InRange(scroll.Offset.Y, endMax - 2, endMax + 2);

            // Back to the first line: offset returns to 0 through the same scroll path.
            vm.Track = vm.Track with { Position = TimeSpan.Zero, Playing = false };
            Settle(window);
            Assert.Equal(0, vm.LyricActiveIndex);
            Assert.Equal(0d, scroll.Offset.Y, 3);
        }
        finally { window.Close(); }
    }

    private static void Settle(Window window)
    {
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }
}
