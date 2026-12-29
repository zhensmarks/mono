using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using BMachine.UI.Controls;
using BMachine.UI.Services;
using BMachine.UI.ViewModels;
using Xunit;

namespace BMachine.UI.RegressionTests;

[Collection("Localization runtime")]
public sealed class DynamicIslandMediaControlTests : LocalizationRuntimeTestBase
{
    private sealed class SlowToggleSource : IIslandMediaSource
    {
        public bool Playing { get; set; } = true;
        public int Toggles { get; private set; }
        public event EventHandler? Changed { add { } remove { } }

        public Task<IslandTrack?> ReadAsync() => Task.FromResult<IslandTrack?>(Track());
        public Task<bool> ControlAsync(IslandMediaAction action)
        {
            if (action != IslandMediaAction.Toggle) return Task.FromResult(false);
            Toggles++;
            Playing = !Playing;
            return Task.FromResult(true);
        }
        public Task<bool> SeekAsync(TimeSpan position) => Task.FromResult(false);
        public IslandTrack Track() => new("slow-toggle", "Example", "Artist", TimeSpan.FromSeconds(5),
            TimeSpan.FromMinutes(3), Playing, true, true, true, true);
    }

    [AvaloniaFact]
    public async Task PauseButtonAppliesOptimisticStateAndKeepsItAfterRefresh()
    {
        var source = new SlowToggleSource();
        var vm = new DynamicIslandViewModel
        {
            IsExpanded = true, DailyPage = "media", ShowDailyTools = true, MediaSource = source
        };
        vm.Track = source.Track();
        var surface = new DynamicIslandSurface { DataContext = vm };
        var window = new Window { Content = surface, Width = vm.ExpandedWidth, Height = vm.ExpandedHeight };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var button = surface.FindControl<Button>("Part_ExpandedPlayPause")!;
            var point = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
            window.MouseMove(point);
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(1, source.Toggles);
            Assert.False(vm.Track!.Playing);
            Assert.False(vm.IsTrackPlaying);

            await Task.Delay(350);
            Dispatcher.UIThread.RunJobs();
            Assert.False(vm.Track!.Playing);
            Assert.False(vm.IsTrackPlaying);
        }
        finally { window.Close(); }
    }
}
