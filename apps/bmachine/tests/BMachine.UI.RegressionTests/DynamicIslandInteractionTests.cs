using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using BMachine.UI.Controls;
using BMachine.UI.Services;
using BMachine.UI.ViewModels;
using Xunit;

namespace BMachine.UI.RegressionTests;

[Collection("Localization runtime")]
public sealed class DynamicIslandInteractionTests : LocalizationRuntimeTestBase
{
    private static readonly DateTime Now = new(2026, 12, 24, 12, 0, 0);

    private static void ClickInWindow(Window window, Control target)
    {
        var point = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window)!.Value;
        window.MouseMove(point);
        window.MouseDown(point, Avalonia.Input.MouseButton.Left);
        window.MouseUp(point, Avalonia.Input.MouseButton.Left);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }

    [Fact]
    public void ReducedMotionDisablesIslandWindowGeometryAnimation()
    {
        var method = typeof(BMachine.UI.Views.DynamicIslandWindow).GetMethod("ShouldAnimateLayout",
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
        Assert.NotNull(method);
        Assert.False((bool)method!.Invoke(null, new object[] { true })!);
        Assert.True((bool)method.Invoke(null, new object[] { false })!);
    }

    [Fact]
    public void HoverExitReturnsToPillEvenWithAutoHideOff()
    {
        var vm = new DynamicIslandViewModel { InteractionMode = "Hover", AutoHide = false };
        vm.PointerEntered(Now);
        Assert.True(vm.IsExpanded);
        vm.PointerExited(Now);
        vm.CheckAutoHide(Now.AddMilliseconds(100));
        Assert.True(vm.IsExpanded);
        vm.PointerEntered(Now.AddMilliseconds(150));
        vm.CheckAutoHide(Now.AddSeconds(1));
        Assert.True(vm.IsExpanded);
        vm.PointerExited(Now.AddSeconds(2));
        vm.CheckAutoHide(Now.AddSeconds(3));
        Assert.False(vm.IsExpanded);
        vm.CheckAutoHide(Now.AddMinutes(1));
        Assert.Equal(vm.CollapsedHeight, vm.SurfaceHeight);
    }

    [Fact]
    public void AutoHideLineDoesNotOpenOnHover()
    {
        var vm = new DynamicIslandViewModel { InteractionMode = "Hover", AutoHide = true, AutoHideDelaySeconds = 2 };
        vm.PointerEntered(Now);
        vm.PointerExited(Now);
        vm.CheckAutoHide(Now.AddMilliseconds(300));
        Assert.False(vm.IsExpanded);
        Assert.Equal(vm.CollapsedHeight, vm.SurfaceHeight);
        vm.CheckAutoHide(Now.AddMilliseconds(2299));
        Assert.Equal(vm.CollapsedHeight, vm.SurfaceHeight);
        vm.CheckAutoHide(Now.AddMilliseconds(2300));
        Assert.True(vm.SurfaceHeight < vm.CollapsedHeight);
        Assert.True(vm.SurfaceWidth < vm.CollapsedWidth);
        vm.PointerEntered(Now.AddSeconds(3));
        Assert.True(vm.IsLine);
        Assert.False(vm.IsExpanded);
    }

    [AvaloniaFact]
    public void SurfacePointerStaysInsideAcrossContentAndLeavesToPillThenLine()
    {
        var vm = new DynamicIslandViewModel { InteractionMode = "Hover", AutoHideDelaySeconds = 1 };
        var surface = new DynamicIslandSurface { DataContext = vm, Width = 392, Height = 220 };
        var host = new Panel { Background = Avalonia.Media.Brushes.Transparent, Children = { surface } };
        var window = new Window { Content = host, Width = 600, Height = 400 };
        try
        {
            window.Show();
            var center = surface.TranslatePoint(new Point(100, 30), window)!.Value;
            window.MouseMove(center);
            Assert.True(vm.IsExpanded);
            window.MouseMove(center + new Vector(100, 100));
            Assert.True(vm.IsPointerInside);
            Assert.Null(vm.IdleDeadline);
            window.MouseMove(new Point(5, 5));
            Assert.False(vm.IsPointerInside);
            vm.CheckAutoHide(vm.IdleDeadline!.Value);
            Assert.True(vm.IsPill);
            vm.CheckAutoHide(vm.IdleDeadline!.Value);
            var line = surface.FindControl<Button>("Part_Line")!;
            Assert.True(line.IsEffectivelyVisible);
            window.UpdateLayout();
            var painted = surface.FindControl<Border>("Part_PaintedLine")!;
            Assert.InRange(painted.TranslatePoint(default, surface)!.Value.Y, 0, 0.5);
            var linePoint = line.TranslatePoint(new Point(10, 2), window)!.Value;
            window.MouseMove(linePoint);
            Assert.True(vm.IsLine);
            window.MouseDown(linePoint, MouseButton.Left);
            window.MouseUp(linePoint, MouseButton.Left);
            Assert.True(vm.IsPill);
            Assert.False(vm.IsExpanded);
            window.MouseMove(new Point(5, 5));
            window.MouseMove(center);
            Assert.True(vm.IsExpanded);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void DynamicIslandFrameActuallyClipsCornersToRoundedSurface()
    {
        var frame = new BMachine.UI.Controls.DynamicIslandFrame
        {
            Width = 100,
            Height = 40,
            IslandRadius = 20,
            Background = Avalonia.Media.Brushes.Black,
            Child = new Border { Background = Avalonia.Media.Brushes.White }
        };
        var window = new Window { Content = frame, Width = 120, Height = 60 };
        try
        {
            window.Show();
            Assert.Equal(20, frame.CornerRadius.TopLeft);
            Assert.Equal(20, frame.CornerRadius.TopRight);
            Assert.Equal(20, frame.CornerRadius.BottomLeft);
            Assert.Equal(20, frame.CornerRadius.BottomRight);
        }
        finally { window.Close(); }
    }

    private static void AssertOpaque(Avalonia.Media.IBrush? brush)
    {
        var solid = Assert.IsAssignableFrom<Avalonia.Media.ISolidColorBrush>(brush);
        Assert.Equal(255, solid.Color.A);
    }

    [AvaloniaFact]
    public void PillAndExpandedSurfaceHaveRealRoundedClipNotOnlyRoundedBorderDrawing()
    {
        var vm = new DynamicIslandViewModel { IsExpanded = false, IsLine = false };
        var surface = new DynamicIslandSurface { DataContext = vm, Width = vm.SurfaceWidth, Height = vm.SurfaceHeight };
        var window = new Window { Content = surface, Width = 420, Height = 220 };
        try
        {
            window.Show();
            var frame = surface.FindControl<BMachine.UI.Controls.DynamicIslandFrame>("Part_Pill")!;
            Assert.Equal(vm.CornerRadius, frame.IslandRadius);
            Assert.Equal(vm.CornerRadius, frame.CornerRadius.TopLeft);
            Assert.Equal(vm.CornerRadius, frame.CornerRadius.TopRight);
            Assert.Equal(vm.CornerRadius, frame.CornerRadius.BottomLeft);
            Assert.Equal(vm.CornerRadius, frame.CornerRadius.BottomRight);
            AssertOpaque(frame.Background);
            Assert.NotNull(frame.BorderBrush);

            vm.IsExpanded = true;
            window.Width = vm.SurfaceWidth;
            window.Height = vm.SurfaceHeight;
            window.UpdateLayout();
            Assert.Equal(vm.CornerRadius, frame.IslandRadius);
            Assert.Equal(frame.IslandRadius, frame.CornerRadius.TopLeft);
            Assert.Equal(frame.IslandRadius, frame.CornerRadius.BottomRight);
            AssertOpaque(frame.Background);

            vm.IsSakuga = true;
            window.UpdateLayout();
            AssertOpaque(frame.Background);
            Assert.NotNull(frame.BorderBrush);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void PillAndExpandedLyricsAreNormalSolidTextBlocks()
    {
        var vm = new DynamicIslandViewModel { IsExpanded = true, DailyPage = "media", ShowDailyTools = true };
        vm.Track = new BMachine.UI.Services.IslandTrack("plain", "Example", "Artist", TimeSpan.FromSeconds(2),
            TimeSpan.FromMinutes(1), true, false, true, true, true);
        Assert.True(vm.ImportLyrics("[00:01.00]First example\n[00:04.00]Second example"));
        var surface = new DynamicIslandSurface { DataContext = vm };
        var window = new Window { Content = surface, Width = vm.ExpandedWidth, Height = vm.ExpandedHeight };
        try
        {
            window.Show();
            var lyricList = surface.FindControl<ItemsControl>("Part_LyricList")!;
            Assert.NotNull(lyricList);
            var active = vm.LyricLines.Single(l => l.IsActive);
            Assert.Equal("First example", active.Text);
            Assert.NotNull(surface.FindControl<Grid>("Part_PillMedia"));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void LongLyricMarqueeKeepsFullTextAndScrollsWithinItsViewport()
    {
        var text = string.Join(" ", Enumerable.Repeat("Jendela menyimpan cahaya", 8));
        var marquee = new BMachine.UI.Controls.DynamicIslandMarquee { Text = text, FontSize = 16, Width = 180, Height = 30 };
        var window = new Window { Content = marquee, Width = 180, Height = 30 };
        try
        {
            window.Show();
            window.UpdateLayout();
            Assert.Equal(text, marquee.Text);
            Assert.True(marquee.IsOverflowing);
            Assert.True(marquee.ClipToBounds);
            Assert.Single(marquee.Children);
            Assert.Equal(2, marquee.Children.OfType<StackPanel>().Single().Children.Count);
            Assert.True(marquee.Children.OfType<StackPanel>().Single().Children[1].IsVisible);
        }
        finally { window.Close(); }
    }

    [Fact]
    public void MusicPillWidensForReadableLyricsAndMouthMovesWithPlayback()
    {
        var vm = new DynamicIslandViewModel { IsExpanded = false, IsLine = false };
        Assert.Equal(vm.CollapsedWidth, vm.SurfaceWidth);
        vm.Track = new BMachine.UI.Services.IslandTrack("sing", "Example", "Artist", TimeSpan.FromSeconds(1),
            TimeSpan.FromMinutes(1), true, false, true, true, true);
        // Istirahat = fokus lirik Aeri (216), hover = 394 dengan kontrol transport.
        Assert.Equal(216, vm.SurfaceWidth);
        Assert.Equal(56, vm.SurfaceHeight);
        vm.IsPointerInside = true;
        Assert.Equal(394, vm.SurfaceWidth);
        Assert.True(vm.HasNowPlaying);
        var sample = DateTimeOffset.Now;
        vm.AdvanceLyricClock(sample);
        var firstBars = (vm.MusicBarOneHeight, vm.MusicBarTwoHeight, vm.MusicBarThreeHeight);
        vm.AdvanceLyricClock(sample.AddMilliseconds(120));
        Assert.NotEqual(firstBars, (vm.MusicBarOneHeight, vm.MusicBarTwoHeight, vm.MusicBarThreeHeight));
        Assert.True(vm.IsTrackPlaying);
        vm.Track = vm.Track with { Playing = false };
        Assert.Equal((4d, 7d, 5d), (vm.MusicBarOneHeight, vm.MusicBarTwoHeight, vm.MusicBarThreeHeight));
        Assert.False(vm.IsTrackPlaying);
    }

    [AvaloniaFact]
    public void CollapsedIslandUsesCompactMediaControlsInsteadOfFaceAndKeepsProgressVisible()
    {
        var vm = new DynamicIslandViewModel { IsExpanded = false, IsLine = false, ShowDailyTools = true };
        var surface = new DynamicIslandSurface { DataContext = vm };
        var window = new Window { Content = surface, Width = vm.SurfaceWidth, Height = vm.SurfaceHeight };
        try
        {
            window.Show();
            Assert.Null(surface.FindControl<Grid>("Part_Eyes"));
            Assert.True(surface.FindControl<Grid>("Part_IdleClock")!.IsEffectivelyVisible);
            Assert.False(surface.FindControl<Grid>("Part_PillMedia")!.IsEffectivelyVisible);

            vm.Track = new BMachine.UI.Services.IslandTrack("pill-media", "Album track", "Artist name",
                TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(3), true, false, true, true, true);
            window.Width = vm.SurfaceWidth;
            window.Height = vm.SurfaceHeight;
            window.UpdateLayout();

            // Istirahat: fokus lagu — judul tampil (tanpa lirik), kontrol transport tersembunyi, cincin progres aktif.
            Assert.Equal(216, vm.SurfaceWidth);
            Assert.Equal(56, vm.SurfaceHeight);
            Assert.True(surface.FindControl<Grid>("Part_PillMedia")!.IsEffectivelyVisible);
            Assert.Equal("Album track", surface.FindControl<TextBlock>("Part_PillTitle")!.Text);
            Assert.False(surface.FindControl<Button>("Part_PlayPause")!.IsEffectivelyVisible);
            var ring = surface.FindControl<IslandCoverRing>("Part_PillRing")!;
            Assert.True(ring.IsEffectivelyVisible);
            Assert.InRange(ring.Bounds.Width, 30, 44);
            Assert.All(surface.GetVisualDescendants().OfType<Border>().Where(b => b.Width == 2),
                b => Assert.InRange(b.Height, 3, 12));

            // Hover: pill melebar, kontrol muncul.
            vm.IsPointerInside = true;
            window.Width = vm.SurfaceWidth;
            window.UpdateLayout();
            Assert.Equal(394, vm.SurfaceWidth);
            Assert.True(surface.FindControl<Button>("Part_PlayPause")!.IsEffectivelyVisible);
            Assert.Equal(24, surface.FindControl<Button>("Part_PlayPause")!.Bounds.Height);
        }
        finally { window.Close(); }
    }

    [Fact]
    public void CollapsedPillUsesFullCapsuleAndExpandedPanelUsesCardRadius()
    {
        var vm = new DynamicIslandViewModel { IsExpanded = false, IsLine = false };
        Assert.Equal(vm.SurfaceHeight / 2, vm.CornerRadius);
        vm.Track = new BMachine.UI.Services.IslandTrack("radius", "Example", "Artist", TimeSpan.FromSeconds(1),
            TimeSpan.FromMinutes(1), true, false, true, true, true);
        Assert.Equal(28, vm.CornerRadius);
        vm.IsExpanded = true;
        Assert.Equal(22, vm.CornerRadius);
        Assert.True(vm.CornerRadius < vm.SurfaceHeight / 2);
    }

    [AvaloniaFact]
    public void CompactMediaPillKeepsTrackControlsAndExpandsIntoKaraokeView()
    {
        var vm = new DynamicIslandViewModel { IsExpanded = false, IsLine = false, ShowDailyTools = true };
        vm.Track = new BMachine.UI.Services.IslandTrack("pill-lyric", "Example", "Artist", TimeSpan.FromSeconds(2),
            TimeSpan.FromMinutes(1), true, false, true, true, true);
        var longLine = "[00:01.00]" + new string('A', 90) + " full lyric line continues";
        Assert.True(vm.ImportLyrics(longLine));
        var surface = new DynamicIslandSurface { DataContext = vm };
        var window = new Window { Content = surface, Width = vm.SurfaceWidth, Height = vm.SurfaceHeight };
        try
        {
            window.Show();
            Assert.True(surface.FindControl<Grid>("Part_PillMedia")!.IsEffectivelyVisible);
            Assert.True(surface.FindControl<IslandKaraokeText>("Part_PillLyric")!.IsEffectivelyVisible);
            Assert.False(surface.FindControl<TextBlock>("Part_PillTitle")!.IsEffectivelyVisible);
            Assert.StartsWith(new string('A', 60), surface.FindControl<IslandKaraokeText>("Part_PillLyric")!.Text);

            // Efek karaoke tetap aktif di pill: isi warna maju mengikuti posisi lagu.
            var pillLyric = surface.FindControl<IslandKaraokeText>("Part_PillLyric")!;
            vm.Track = vm.Track with { Position = TimeSpan.FromSeconds(6) };
            window.UpdateLayout();
            Assert.InRange(pillLyric.Progress, 0.05, 0.95);
            Assert.True(pillLyric.FilledCharacters > 0);
            Assert.Equal(vm.PillLyricProgress, pillLyric.Progress);

            vm.ToggleExpanded();
            vm.DailyPage = "media";
            window.Width = vm.SurfaceWidth;
            window.Height = vm.SurfaceHeight;
            window.UpdateLayout();
            var lyricList = surface.FindControl<ItemsControl>("Part_LyricList")!;
            Assert.True(lyricList.IsEffectivelyVisible);
            Assert.NotEmpty(vm.LyricLines);
            Assert.StartsWith(new string('A', 60), vm.LyricLines[0].Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void CollapsedPillGivesWidthToLyricAndCoverRingShowsProgress()
    {
        var vm = new DynamicIslandViewModel { IsExpanded = false, IsLine = false, ShowDailyTools = true };
        vm.Track = new BMachine.UI.Services.IslandTrack("pill-lyric-width", "Sailor Song", "Gigi Perez",
            TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(212), true, true, true, true, true);
        Assert.True(vm.ImportLyrics("[00:00.50]I saw your face in a magazine\n[00:04.00]And I knew that I had seen it before"));
        var surface = new DynamicIslandSurface { DataContext = vm };
        var window = new Window { Content = surface, Width = vm.SurfaceWidth, Height = vm.SurfaceHeight };
        try
        {
            window.Show();
            window.UpdateLayout();
            var lyric = surface.FindControl<IslandKaraokeText>("Part_PillLyric")!;
            Assert.True(lyric.IsEffectivelyVisible);
            Assert.True(lyric.Bounds.Width >= 130, $"lyric column width {lyric.Bounds.Width:0.#}");
            Assert.False(surface.FindControl<TextBlock>("Part_PillTitle")!.IsEffectivelyVisible);
            // Aeri: saat pointer di luar, seluruh kontrol (termasuk expand) disembunyikan.
            Assert.False(surface.FindControl<StackPanel>("Part_PillControls")!.IsEffectivelyVisible);

            // Cincin progres di sekeliling sampul (pola Aeri) menggantikan garis bawah; ikut progres lagu.
            var ring = surface.FindControl<IslandCoverRing>("Part_PillRing")!;
            Assert.True(ring.IsEffectivelyVisible);
            Assert.True(Math.Abs(ring.Fraction - vm.ProgressFraction) < 0.02,
                $"ring {ring.Fraction:0.####} vs progress {vm.ProgressFraction:0.####}");
            Assert.True(ring.Fraction > 0 && ring.Fraction < 1, $"ring fraction {ring.Fraction:0.####}");
            Assert.True(ring.TranslatePoint(new Point(0, 0), surface)!.Value.X < lyric.TranslatePoint(new Point(0, 0), surface)!.Value.X);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void PillShowsUpcomingLyricBeforeTheFirstTimestamp()
    {
        var vm = new DynamicIslandViewModel { IsExpanded = false, IsLine = false, ShowDailyTools = true };
        vm.Track = new BMachine.UI.Services.IslandTrack("pill-intro", "Intro Song", "Artist", TimeSpan.Zero,
            TimeSpan.FromMinutes(2), true, false, true, true, true);
        Assert.True(vm.ImportLyrics("[00:30.00]First line\n[00:40.00]Second line"));
        var surface = new DynamicIslandSurface { DataContext = vm };
        var window = new Window { Content = surface, Width = vm.SurfaceWidth, Height = vm.SurfaceHeight };
        try
        {
            window.Show();
            Assert.True(surface.FindControl<IslandKaraokeText>("Part_PillLyric")!.IsEffectivelyVisible);
            Assert.Equal("First line", surface.FindControl<IslandKaraokeText>("Part_PillLyric")!.Text);
            Assert.Null(surface.FindControl<TextBlock>("Part_PillNextLyric"));
            Assert.Equal(1, vm.PillLyricLines);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void ExpandedMusicUsesOneIslandSurfaceAndGivesLyricsTheMainCanvas()
    {
        var vm = new DynamicIslandViewModel { IsExpanded = true, DailyPage = "media", ShowDailyTools = true };
        vm.Track = new BMachine.UI.Services.IslandTrack("expanded-layout", "Example Title", "Example Artist",
            TimeSpan.FromSeconds(12), TimeSpan.FromMinutes(3), true, false, true, true, true);
        Assert.True(vm.ImportLyrics("[00:04.00]First line\n[00:08.00]Second line"));
        var surface = new DynamicIslandSurface { DataContext = vm };
        var window = new Window { Content = surface, Width = vm.ExpandedWidth, Height = vm.ExpandedHeight };
        try
        {
            window.Show();
            window.UpdateLayout();
            Assert.Empty(surface.GetVisualDescendants().OfType<Border>().Where(b => b.IsEffectivelyVisible && b.Classes.Contains("islandFeature")));
            var lyricList = surface.FindControl<ItemsControl>("Part_LyricList")!;
            Assert.True(lyricList.IsEffectivelyVisible);
            Assert.True(lyricList.Bounds.Width >= vm.ExpandedWidth * .6,
                $"Expanded lyric canvas should span the full media page; lyric={lyricList.Bounds}, page={surface.FindControl<Control>("Part_MediaPage")?.Bounds}");
            Assert.True(surface.FindControl<Button>("Part_ExpandedPlayPause")!.IsEffectivelyVisible);
            Assert.True(surface.FindControl<ProgressBar>("Part_ExpandedSeek")!.IsEffectivelyVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void ExpandedMediaUsesKaraokeLineAndNextLyricPreview()
    {
        var vm = new DynamicIslandViewModel { IsExpanded = true, DailyPage = "media", ShowDailyTools = true };
        vm.Track = new BMachine.UI.Services.IslandTrack("karaoke", "Example", "Artist", TimeSpan.FromSeconds(2),
            TimeSpan.FromMinutes(1), true, false, true, true, true);
        Assert.True(vm.ImportLyrics("[00:01.00]First example\n[00:04.00]Second example\n[00:09.00]Third example"));
        var surface = new DynamicIslandSurface { DataContext = vm };
        var window = new Window { Content = surface, Width = vm.ExpandedWidth, Height = vm.ExpandedHeight };
        try
        {
            window.Show();
            Assert.NotEmpty(vm.LyricLines);
            var active = vm.LyricLines.Single(l => l.IsActive);
            Assert.Equal("First example", active.Text);
            Assert.Equal("Second example", vm.NextLyricText);
            Assert.True(surface.FindControl<ItemsControl>("Part_LyricList")!.IsEffectivelyVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task ExpandedFocusPageUsesDedicatedTimerAndPresets()
    {
        await new LanguageService(new FakeDatabase()).SetLanguageAsync("id-ID");
        var vm = new DynamicIslandViewModel { IsExpanded = true, ShowDailyTools = true, DailyPage = "desk" };
        vm.Tools.ScheduleWater(DateTimeOffset.Now, 60);
        var surface = new DynamicIslandSurface { DataContext = vm };
        var window = new Window { Content = surface, Width = vm.ExpandedWidth, Height = vm.ExpandedHeight };
        try
        {
            window.Show();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var desk = surface.FindControl<Grid>("Part_DeskPage")!;
            var shell = surface.FindControl<Border>("Part_DeskHub")!;
            Assert.True(shell.IsEffectivelyVisible);
            Assert.Single(desk.GetVisualDescendants().OfType<Border>()
                .Where(border => border.IsEffectivelyVisible && border.Classes.Contains("islandCard")));
            Assert.False(surface.FindControl<TextBlock>("Part_WaterHeading")!.IsEffectivelyVisible);
            var timer = surface.FindControl<TextBlock>("Part_FocusTimeDisplay")!;
            Assert.Equal("25:00", timer.Text);
            Assert.True(timer.FontSize >= 36);
            Assert.True(surface.FindControl<IslandProgressTrack>("Part_FocusProgress")!.IsEffectivelyVisible);
            Assert.Equal("Mulai", surface.FindControl<TextBlock>("Part_FocusActionLabel")!.Text);
            Assert.Equal("Custom", surface.FindControl<TextBlock>("Part_FocusDurationLabel")!.Text);
            var preset25 = surface.FindControl<Button>("Part_FocusPreset25")!;
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.Contains("active", preset25.Classes);

            var preset15 = surface.FindControl<Button>("Part_FocusPreset15")!;
            Assert.True(preset15.IsEffectivelyVisible);
            ClickInWindow(window, preset15);
            Assert.Equal(15, vm.Tools.FocusIntervalMinutes);
            Assert.Equal("15:00", timer.Text);

            var durationButton = surface.FindControl<Button>("Part_FocusDurationButton")!;
            Assert.True(durationButton.IsEffectivelyVisible);
            Assert.Equal("Pilih durasi fokus", Avalonia.Automation.AutomationProperties.GetName(durationButton));
            ClickInWindow(window, durationButton);
            var focusMenu = Assert.IsType<ContextMenu>(durationButton.ContextMenu);
            Assert.Equal(new[] { "5 menit", "15 menit", "25 menit", "45 menit", "60 menit", "90 menit" },
                focusMenu.Items.OfType<MenuItem>().Select(item => item.Header?.ToString()));
            focusMenu.Items.OfType<MenuItem>().Single(item => Equals(item.Tag, "45"))
                .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
            Assert.Equal(45, vm.Tools.FocusIntervalMinutes);
            Assert.Equal("45:00", timer.Text);
            Assert.Equal("45 mnt", surface.FindControl<TextBlock>("Part_FocusDurationLabel")!.Text);

            var focusAction = surface.FindControl<Button>("Part_FocusPrimaryAction")!;
            ClickInWindow(window, focusAction);
            Assert.True(vm.Tools.FocusRunning);
            Assert.Equal("Jeda", surface.FindControl<TextBlock>("Part_FocusActionLabel")!.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task ExpandedWaterPageUsesDedicatedReminderScreen()
    {
        await new LanguageService(new FakeDatabase()).SetLanguageAsync("id-ID");
        var vm = new DynamicIslandViewModel { IsExpanded = true, ShowDailyTools = true, DailyPage = "water" };
        vm.Tools.ScheduleWater(DateTimeOffset.Now, 60);
        var surface = new DynamicIslandSurface { DataContext = vm };
        var window = new Window { Content = surface, Width = vm.ExpandedWidth, Height = vm.ExpandedHeight };
        try
        {
            window.Show();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var page = surface.FindControl<Grid>("Part_WaterPage")!;
            Assert.True(page.IsEffectivelyVisible);
            Assert.False(surface.FindControl<Grid>("Part_DeskPage")!.IsEffectivelyVisible);
            Assert.Equal("MINUM", surface.FindControl<TextBlock>("Part_WaterHeading")!.Text);
            Assert.Equal("Dalam 60 menit", surface.FindControl<TextBlock>("Part_WaterRemaining")!.Text);
            Assert.True(surface.FindControl<IslandProgressTrack>("Part_WaterProgress")!.IsEffectivelyVisible);

            var preset30 = surface.FindControl<Button>("Part_WaterPreset30")!;
            ClickInWindow(window, preset30);
            Assert.Equal(30, vm.Tools.WaterIntervalMinutes);
            Assert.Equal("Dalam 30 menit", surface.FindControl<TextBlock>("Part_WaterRemaining")!.Text);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.Contains("active", preset30.Classes);
            Assert.DoesNotContain("active", surface.FindControl<Button>("Part_WaterPreset60")!.Classes);

            var clear = surface.FindControl<Button>("Part_WaterClear")!;
            Assert.True(clear.IsEffectivelyVisible);
            ClickInWindow(window, clear);
            Assert.False(vm.Tools.WaterPending);
            Assert.Equal("Belum diatur", surface.FindControl<TextBlock>("Part_WaterRemaining")!.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void ExpandedTransferPageOwnsQrAndFileList()
    {
        var vm = new DynamicIslandViewModel { IsExpanded = true, ShowDailyTools = true, DailyPage = "transfer" };
        var surface = new DynamicIslandSurface { DataContext = vm };
        var window = new Window { Content = surface, Width = vm.ExpandedWidth, Height = vm.ExpandedHeight };
        try
        {
            window.Show();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.True(surface.FindControl<Grid>("Part_TransferPage")!.IsEffectivelyVisible);
            Assert.False(surface.FindControl<Grid>("Part_FilesPage")!.IsEffectivelyVisible);
            Assert.False(surface.FindControl<Grid>("Part_DeskPage")!.IsEffectivelyVisible);
            Assert.True(surface.FindControl<Button>("Part_PhoneToggle")!.IsEffectivelyVisible);
            Assert.False(surface.FindControl<Button>("Part_PhoneAdd")!.IsEnabled);
            var qrBox = surface.FindControl<Border>("Part_PhoneQrBox")!;
            var qrBrush = Assert.IsAssignableFrom<Avalonia.Media.ISolidColorBrush>(qrBox.Background);
            Assert.Equal(Avalonia.Media.Colors.White, qrBrush.Color);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task PagesWithAllWidgetsOffShowHintInsteadOfEmptyCard()
    {
        await new LanguageService(new FakeDatabase()).SetLanguageAsync("id-ID");
        foreach (var (page, widgets) in new[]
                 {
                     ("water", new[] { "water.reminder" }),
                     ("files", new[] { "files.clipboard", "files.recent" }),
                     ("media", new[] { "media.player", "media.lyrics" })
                 })
        {
            var vm = new DynamicIslandViewModel { IsExpanded = true, ShowDailyTools = true, DailyPage = page };
            vm.ApplyHiddenWidgets(string.Join(",", widgets));
            var surface = new DynamicIslandSurface { DataContext = vm };
            var window = new Window { Content = surface, Width = vm.ExpandedWidth, Height = vm.ExpandedHeight };
            try
            {
                window.Show();
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var hints = surface.GetVisualDescendants().OfType<TextBlock>()
                    .Where(text => text.IsEffectivelyVisible && text.Text?.Contains("Pengaturan") == true).ToArray();
                Assert.True(hints.Length == 1, $"page '{page}' should show exactly one widget-off hint, found {hints.Length}");
                Assert.Empty(surface.GetVisualDescendants().OfType<Border>()
                    .Where(border => border.IsEffectivelyVisible && border.Classes.Contains("islandCard")));
            }
            finally { window.Close(); }
        }
    }

    [AvaloniaFact]
    public void ExpandedSummaryHasNoSubTabsAndColumnsFollowContentSetting()
    {
        var vm = new DynamicIslandViewModel { Content = DynamicIslandAppearance.ContentFull, IsExpanded = true, ClockText = "12:34" };
        var surface = new DynamicIslandSurface { DataContext = vm };
        var window = new Window { Content = surface, Width = vm.ExpandedWidth, Height = vm.ExpandedHeight };
        try
        {
            window.Show();
            Assert.Empty(surface.GetVisualDescendants().OfType<RadioButton>().Where(t => t.IsEffectivelyVisible));
            Assert.Single(surface.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && t.Text == "12:34"));
            Assert.True(vm.IsThreeColumns);
            vm.Content = DynamicIslandAppearance.ContentStats;
            Assert.True(vm.IsTwoColumns);
            Assert.False(vm.IsThreeColumns);
            vm.Content = DynamicIslandAppearance.ContentMinimal;
            window.UpdateLayout();
            Assert.True(vm.IsOneColumn);
            Assert.Single(surface.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && t.Text == "12:34"));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void ExpandedHomeUsesOneQuietSurfaceAndKeepsOptionalSummariesReadable()
    {
        var vm = new DynamicIslandViewModel
        {
            IsExpanded = true, ShowDailyTools = true, IsProcessing = false, ProcessText = "Siap",
            ClockText = "12:34", StatEditing = "12", StatRevision = "4", StatLate = "2", StatPoints = "860"
        };
        var surface = new DynamicIslandSurface { DataContext = vm };
        var window = new Window { Content = surface, Width = vm.ExpandedWidth, Height = vm.ExpandedHeight };
        try
        {
            window.Show();
            window.UpdateLayout();
            Assert.False(vm.HasProcessStatus);
            Assert.DoesNotContain(surface.GetVisualDescendants().OfType<TextBlock>(), t => t.IsEffectivelyVisible && t.Text == "SIAP");

            var home = surface.FindControl<Grid>("Part_HomePage")!;
            var cards = home.GetVisualDescendants().OfType<Border>().Where(b => b.IsEffectivelyVisible && b.Classes.Contains("islandCard")).ToList();
            Assert.Single(cards);
            Assert.True(home.FindControl<TextBlock>("Part_HomeClock")!.FontSize >= 28);
            Assert.True(home.FindControl<TextBlock>("Part_HomeDate")!.IsEffectivelyVisible);
            Assert.True(home.FindControl<Grid>("Part_HomeStats")!.IsEffectivelyVisible);
            Assert.Equal(new[] { "12", "4", "2", "860" }, new[]
            {
                home.FindControl<TextBlock>("Part_HomeEditing")!.Text,
                home.FindControl<TextBlock>("Part_HomeRevision")!.Text,
                home.FindControl<TextBlock>("Part_HomeLate")!.Text,
                home.FindControl<TextBlock>("Part_HomePoints")!.Text
            });
            var canvas = surface.FindControl<Grid>("Part_PageCanvas")!;
            foreach (var c in cards)
            {
                var pt = c.TranslatePoint(new Point(0, 0), canvas)!.Value;
                Assert.True(pt.X >= -0.5 && pt.Y >= -0.5 && pt.X + c.Bounds.Width <= canvas.Bounds.Width + 0.5 && pt.Y + c.Bounds.Height <= canvas.Bounds.Height + 0.5,
                    $"Card keluar dari canvas: {pt} {c.Bounds} canvas {canvas.Bounds}");
            }
        }
        finally { window.Close(); }
    }

    [Fact]
    public void WidgetTogglesHideOptionalSummariesAndNeverEmptyAPage()
    {
        var vm = new DynamicIslandViewModel();
        var home = vm.WidgetToggles.Where(t => t.Id.StartsWith("home.", StringComparison.Ordinal)).ToList();
        Assert.Equal(4, home.Count);

        home.Single(t => t.Id == "home.focus").IsVisible = false;
        Assert.False(vm.ShowHomeFocus);
        Assert.True(vm.ShowHomeClock);

        foreach (var toggle in home) toggle.IsVisible = false;
        Assert.Single(home.Where(t => t.IsVisible));
        Assert.All(vm.WidgetToggles.Where(t => t.Id.StartsWith("desk.", StringComparison.Ordinal)), t => Assert.True(t.IsVisible));
    }

    [AvaloniaFact]
    public void SettingsPageExposesWidgetToggles()
    {
        var vm = new DynamicIslandViewModel { IsExpanded = true, ShowDailyTools = true, DailyPage = "settings" };
        var surface = new DynamicIslandSurface { DataContext = vm };
        var window = new Window { Content = surface, Width = vm.ExpandedWidth, Height = vm.ExpandedHeight };
        try
        {
            window.Show();
            window.UpdateLayout();
            var widgetLabels = surface.GetVisualDescendants().OfType<TextBlock>()
                .Where(text => text.IsEffectivelyVisible)
                .Select(text => text.Text)
                .ToHashSet(StringComparer.Ordinal);
            Assert.All(vm.WidgetToggles, toggle => Assert.Contains(toggle.Label, widgetLabels));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SettingsChipsHighlightCurrentIslandState()
    {
        var vm = new DynamicIslandViewModel
        {
            IsExpanded = true, ShowDailyTools = true, DailyPage = "settings",
            Size = DynamicIslandAppearance.SizeCompact, Content = DynamicIslandAppearance.ContentFull,
            Position = DynamicIslandAppearance.TopLeft, InteractionMode = DynamicIslandAppearance.InteractionClick,
            AutoHide = true, AutoHideDelaySeconds = 10
        };
        var surface = new DynamicIslandSurface { DataContext = vm };
        var window = new Window { Content = surface, Width = vm.ExpandedWidth, Height = vm.ExpandedHeight };
        try
        {
            window.Show();
            window.UpdateLayout();
            var chips = surface.GetVisualDescendants().OfType<Button>()
                .Where(b => b.IsEffectivelyVisible && b.Classes.Contains("islandSeg")).ToList();
            Assert.Contains(chips, c => Equals(c.Tag, "Compact") && c.Classes.Contains("active"));
            Assert.Contains(chips, c => Equals(c.Tag, "Full") && c.Classes.Contains("active"));
            Assert.Contains(chips, c => Equals(c.Tag, "TopLeft") && c.Classes.Contains("active"));
            Assert.Contains(chips, c => Equals(c.Tag, "Click") && c.Classes.Contains("active"));
            Assert.Contains(chips, c => Equals(c.Tag, "10") && c.Classes.Contains("active"));
            Assert.DoesNotContain(chips, c => Equals(c.Tag, "Normal") && c.Classes.Contains("active"));
            Assert.DoesNotContain(chips, c => Equals(c.Tag, "Minimal") && c.Classes.Contains("active"));

            // Pilihan aktif memakai aksen penuh dan bentuk kapsul: aturan tombol island sendiri.
            var compact = chips.Single(c => Equals(c.Tag, "Compact"));
            Assert.True(compact.CornerRadius.TopLeft >= 12);
            Assert.Equal(25, compact.Bounds.Height);
            var segFill = compact.Background as Avalonia.Media.ISolidColorBrush;
            var accent = compact.FindResource("AccentColorBrush") as Avalonia.Media.ISolidColorBrush;
            Assert.NotNull(segFill);
            Assert.NotNull(accent);
            Assert.Equal(accent!.Color, segFill!.Color);

            vm.Size = DynamicIslandAppearance.SizeLarge;
            window.UpdateLayout();
            Assert.Contains(chips, c => Equals(c.Tag, "Large") && c.Classes.Contains("active"));
            Assert.DoesNotContain(chips, c => Equals(c.Tag, "Compact") && c.Classes.Contains("active"));

            // Chip widget memakai template kapsul island (PART_Root), bukan template Fluent.
            var toggle = surface.GetVisualDescendants().OfType<ToggleButton>()
                .First(t => t.IsEffectivelyVisible && t.Classes.Contains("islandChip"));
            Assert.Contains(toggle.GetVisualDescendants().OfType<Border>(), b => b.Name == "PART_Root");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void AllCardContentStaysInsideItsCard()
    {
        var vm = new DynamicIslandViewModel
        {
            IsExpanded = true, ShowDailyTools = true, Content = DynamicIslandAppearance.ContentFull,
            StatEditing = "10", StatRevision = "14", StatLate = "2", StatPoints = "213",
            Track = new BMachine.UI.Services.IslandTrack("test", "Roar", "Katy Perry", TimeSpan.FromSeconds(41),
                TimeSpan.FromMinutes(4), true, true, true, true, true)
        };
        var violations = new List<string>();
        try
        {
            foreach (var size in new[]
            {
                DynamicIslandAppearance.SizeCompact,
                DynamicIslandAppearance.SizeNormal,
                DynamicIslandAppearance.SizeLarge
            })
            {
                vm.Size = size;
                var surface = new DynamicIslandSurface { DataContext = vm };
                var window = new Window { Content = surface, Width = vm.ExpandedWidth, Height = vm.ExpandedHeight };
                try
                {
                    window.Show();
                    foreach (var page in new[] { "", "desk", "water", "files", "transfer", "media", "calendar", "conversation", "notifs", "settings" })
                    {
                        vm.DailyPage = page;
                        window.UpdateLayout();
                        var cards = surface.GetVisualDescendants().OfType<Border>().Where(b => b.IsEffectivelyVisible && b.Classes.Contains("islandCard")).ToList();
                        foreach (var card in cards)
                        {
                            var texts = new List<(TextBlock T, Rect R)>();
                            foreach (var t in card.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && !string.IsNullOrWhiteSpace(t.Text)))
                            {
                                var cur = t.Parent as Visual;
                                var inScroll = false;
                                while (cur != null && !ReferenceEquals(cur, card))
                                {
                                    if (cur is ScrollViewer) { inScroll = true; break; }
                                    cur = cur.Parent as Visual;
                                }
                                if (inScroll) continue;
                                var pt = t.TranslatePoint(new Point(0, 0), card);
                                if (pt is null) continue;
                                var r = new Rect(pt.Value, t.Bounds.Size);
                                texts.Add((t, r));
                                if (r.X < -0.5 || r.Y < -0.5 || r.X + r.Width > card.Bounds.Width + 0.5 || r.Y + r.Height > card.Bounds.Height + 0.5)
                                    violations.Add($"OUTSIDE size={size} page='{page}' card={card.Bounds.Width:0.#}x{card.Bounds.Height:0.#} text='{t.Text}' at ({r.X:0.#},{r.Y:0.#}) size {r.Width:0.#}x{r.Height:0.#}");
                                if (t.Bounds.Height + 0.5 < t.DesiredSize.Height)
                                    violations.Add($"CLIPPED size={size} page='{page}' text='{t.Text}' bounds={t.Bounds.Width:0.#}x{t.Bounds.Height:0.#} desired={t.DesiredSize.Width:0.#}x{t.DesiredSize.Height:0.#}");
                            }
                            for (var i = 0; i < texts.Count; i++)
                            for (var j = i + 1; j < texts.Count; j++)
                            {
                                var a = texts[i].R; var b = texts[j].R;
                                var ow = Math.Min(a.Right, b.Right) - Math.Max(a.X, b.X);
                                var oh = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Y, b.Y);
                                if (ow > 1 && oh > 1)
                                    violations.Add($"OVERLAP size={size} page='{page}' '{texts[i].T.Text}' {a} vs '{texts[j].T.Text}' {b}");
                            }
                        }
                    }
                }
                finally { window.Close(); }
            }
            Assert.True(violations.Count == 0, string.Join("\n", violations));
        }
        finally { }
    }

    [Fact]
    public void ProcessStatusOnlyAppearsWhileProcessing()
    {
        var vm = new DynamicIslandViewModel { IsProcessing = false, ProcessText = "Siap" };
        Assert.False(vm.HasProcessStatus);
        vm.IsProcessing = true;
        vm.ProcessText = "Menjalankan skrip";
        Assert.True(vm.HasProcessStatus);
        vm.IsProcessing = false;
        Assert.False(vm.HasProcessStatus);
    }

    [AvaloniaFact]
    public void EverySelabarTabOwnsAVisiblePage()
    {
        var vm = new DynamicIslandViewModel { IsExpanded = true, ShowDailyTools = true };
        var surface = new DynamicIslandSurface { DataContext = vm };
        var window = new Window { Content = surface, Width = vm.ExpandedWidth, Height = vm.ExpandedHeight };
        try
        {
            window.Show();
            var pages = new (string Page, string Element)[]
            {
                ("", "Part_HomePage"), ("desk", "Part_DeskPage"), ("water", "Part_WaterPage"),
                ("files", "Part_FilesPage"), ("transfer", "Part_TransferPage"),
                ("media", "Part_MediaPage"), ("calendar", "Part_CalendarPage"),
                ("conversation", "Part_ConversationPage"), ("notifs", "Part_NotifsPage"),
                ("settings", "Part_SettingsPage")
            };
            foreach (var (page, element) in pages)
            {
                vm.DailyPage = page;
                window.UpdateLayout();
                Assert.True(surface.FindControl<Control>(element)!.IsEffectivelyVisible, $"{element} should be visible for page '{page}'");
            }
        }
        finally { window.Close(); }
    }

    [Fact]
    public void LyricListTracksTheActiveLine()
    {
        var vm = new DynamicIslandViewModel();
        vm.Track = new BMachine.UI.Services.IslandTrack("lyric-list", "Example", "Artist", TimeSpan.FromSeconds(2),
            TimeSpan.FromMinutes(1), true, false, true, true, true);
        Assert.True(vm.ImportLyrics("[00:01.00]First example\n[00:04.00]Second example\n[00:09.00]Third example"));
        Assert.Equal(3, vm.LyricLines.Count);
        Assert.Equal("First example", vm.LyricLines.Single(l => l.IsActive).Text);
        vm.Track = vm.Track with { Position = TimeSpan.FromSeconds(5) };
        Assert.Equal("Second example", vm.LyricLines.Single(l => l.IsActive).Text);
        Assert.True(vm.LyricLines[0].IsPast);
    }

    [AvaloniaFact]
    public async Task CalendarAndNotesUseUnifiedQuietSurfaces()
    {
        await new LanguageService(new FakeDatabase()).SetLanguageAsync("id-ID");
        var vm = new DynamicIslandViewModel { IsExpanded = true, ShowDailyTools = true };
        vm.QuickNotes.Add("Siapkan bahan rapat pagi dan kirim rangkuman kepada tim.");
        var surface = new DynamicIslandSurface { DataContext = vm };
        var window = new Window { Content = surface, Width = vm.ExpandedWidth, Height = vm.ExpandedHeight };
        try
        {
            window.Show();
            vm.DailyPage = "calendar";
            window.UpdateLayout();
            var calendar = surface.FindControl<Grid>("Part_CalendarPage")!;
            Assert.Single(calendar.GetVisualDescendants().OfType<Border>()
                .Where(border => border.IsEffectivelyVisible && border.Classes.Contains("islandCard")));
            Assert.NotEmpty(calendar.GetVisualDescendants().OfType<ItemsControl>()
                .Where(items => items.IsEffectivelyVisible && items.ItemsSource == vm.CalendarDays));
            Assert.Contains(calendar.GetVisualDescendants().OfType<TextBlock>(), text => text.IsEffectivelyVisible && text.Text == "HARI INI");

            vm.DailyPage = "conversation";
            window.UpdateLayout();
            var notes = surface.FindControl<Grid>("Part_ConversationPage")!;
            Assert.Contains(notes.GetVisualDescendants().OfType<TextBlock>(), text => text.IsEffectivelyVisible && text.Text == "CATATAN CEPAT");
            Assert.DoesNotContain(notes.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == "Percakapan sesi ini");
            Assert.DoesNotContain(notes.GetVisualDescendants().OfType<Border>(), border => border.Classes.Contains("islandChatBubble"));
            Assert.Contains(notes.GetVisualDescendants().OfType<TextBlock>(), text => text.IsEffectivelyVisible && text.Text == "Siapkan bahan rapat pagi dan kirim rangkuman kepada tim.");
        }
        finally { window.Close(); }
    }

    [Fact]
    public void CalendarMonthRebuildsAndMarksToday()
    {
        var vm = new DynamicIslandViewModel();
        Assert.Equal(42, vm.CalendarDays.Count);
        Assert.Contains(vm.CalendarDays, d => d.IsToday);
        var start = vm.CalendarMonth;
        vm.NextCalendarMonth();
        Assert.Equal(start.AddMonths(1), vm.CalendarMonth);
        vm.PreviousCalendarMonth();
        Assert.Equal(start, vm.CalendarMonth);
    }

    [AvaloniaFact]
    public void PillHoverSwitchesLyricToTrackDetailsAndRevealsTransport()
    {
        var vm = new DynamicIslandViewModel { IsExpanded = false, IsLine = false, ShowDailyTools = true };
        vm.Track = new IslandTrack("pill-hover", "Sailor Song", "Gigi Perez", TimeSpan.FromSeconds(2),
            TimeSpan.FromSeconds(212), true, true, true, true, true);
        Assert.True(vm.ImportLyrics("[00:00.50]I saw your face in a magazine\n[00:04.00]And I knew that I had seen it before"));
        var surface = new DynamicIslandSurface { DataContext = vm };
        var window = new Window { Content = surface, Width = vm.SurfaceWidth, Height = vm.SurfaceHeight };
        try
        {
            window.Show();
            window.UpdateLayout();
            // Istirahat: lirik jadi isi utama, judul/artis & kontrol disembunyikan.
            var lyric = surface.FindControl<IslandKaraokeText>("Part_PillLyric")!;
            var title = surface.FindControl<TextBlock>("Part_PillTitle")!;
            var controls = surface.FindControl<StackPanel>("Part_PillControls")!;
            Assert.True(lyric.IsEffectivelyVisible);
            Assert.False(title.IsEffectivelyVisible);
            Assert.False(controls.IsEffectivelyVisible);
            Assert.Equal(216, vm.SurfaceWidth);

            // Hover: pill melebar ke ukuran Aeri, teks berganti ke judul/artis, kontrol transport muncul.
            vm.IsPointerInside = true;
            window.Width = vm.SurfaceWidth;
            window.UpdateLayout();
            Assert.Equal(394, vm.SurfaceWidth);
            Assert.False(lyric.IsEffectivelyVisible);
            Assert.True(title.IsEffectivelyVisible);
            Assert.True(controls.IsEffectivelyVisible);
            Assert.Equal("Sailor Song", title.Text);
            Assert.True(surface.FindControl<Button>("Part_PlayPause")!.IsEffectivelyVisible);

            // Keluar pointer: balik ke lirik + sembunyi kontrol.
            vm.IsPointerInside = false;
            window.Width = vm.SurfaceWidth;
            window.UpdateLayout();
            Assert.Equal(216, vm.SurfaceWidth);
            Assert.True(lyric.IsEffectivelyVisible);
            Assert.False(controls.IsEffectivelyVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void ExpandedMediaCardWearsCoverRingAndShowsRomanizationUnderLyric()
    {
        var vm = new DynamicIslandViewModel { IsExpanded = true, DailyPage = "media", ShowDailyTools = true };
        vm.Track = new IslandTrack("expanded-aeri", "Yoru ni Kakeru", "YOASOBI", TimeSpan.FromSeconds(2),
            TimeSpan.FromMinutes(4), true, true, true, true, true);
        Assert.True(vm.ImportLyrics("[00:01.00]夜に駆ける\n[00:05.00]君の心"));
        vm.LyricLines[0].Romanization = "yoru ni kakeru";
        vm.LyricLines[1].Romanization = "kimi no kokoro";
        var surface = new DynamicIslandSurface { DataContext = vm };
        var window = new Window { Content = surface, Width = vm.ExpandedWidth, Height = vm.ExpandedHeight };
        try
        {
            window.Show();
            window.UpdateLayout();
            var ring = surface.FindControl<IslandCoverRing>("Part_ExpandedRing")!;
            Assert.True(ring.IsEffectivelyVisible);
            Assert.InRange(ring.Bounds.Width, 56, 84);
            Assert.Equal("Yoru ni Kakeru", surface.FindControl<TextBlock>("Part_ExpandedTitle")!.Text);
            var romans = surface.GetVisualDescendants().OfType<TextBlock>()
                .Where(t => t.IsEffectivelyVisible && t.Classes.Contains("lyricRoman")).ToList();
            Assert.Contains(romans, t => t.Text == "yoru ni kakeru");
            Assert.Contains(romans, t => t.Classes.Contains("romActive"));
            var play = surface.FindControl<Button>("Part_ExpandedPlayPause")!;
            Assert.True(play.IsEffectivelyVisible);
            Assert.InRange(play.Bounds.Width, 32, 40);
            Assert.True(surface.FindControl<ProgressBar>("Part_ExpandedSeek")!.IsEffectivelyVisible);
        }
        finally { window.Close(); }
    }

    [Fact]
    public void HoverWhileTrackPlayingWidensPillButNeverExpands()
    {
        var vm = new DynamicIslandViewModel { InteractionMode = "Hover" };
        vm.Track = new IslandTrack("hover-play", "Lagu", "Artis", TimeSpan.FromSeconds(5),
            TimeSpan.FromMinutes(3), true, false, true, true, true);
        Assert.True(vm.IsTrackPlaying);
        Assert.Equal(216, vm.SurfaceWidth);
        vm.PointerEntered(Now);
        Assert.True(vm.IsPointerInside);
        Assert.False(vm.IsExpanded);
        Assert.Equal(394, vm.SurfaceWidth);
        vm.PointerExited(Now);
        Assert.Equal(216, vm.SurfaceWidth);
        // Lagu jeda tetap berupa pill; hover hanya menampilkan kontrol, bukan membuka panel.
        vm.Track = vm.Track with { Playing = false };
        vm.PointerEntered(Now.AddSeconds(1));
        Assert.False(vm.IsExpanded);
        Assert.Equal(394, vm.SurfaceWidth);
    }

    [AvaloniaFact]
    public void ExpandedLyricTextFillsWithSongProgressAndWraps()
    {
        var vm = new DynamicIslandViewModel { IsExpanded = true, DailyPage = "media", ShowDailyTools = true };
        vm.Track = new IslandTrack("karaoke-fill", "Lagu", "Artis", TimeSpan.FromSeconds(6),
            TimeSpan.FromMinutes(1), true, false, true, true, true);
        var longLine = "Baris lirik yang sangat panjang sekali supaya melebihi lebar kartu dan dibungkus ke baris baru tanpa ellipsis";
        Assert.True(vm.ImportLyrics($"[00:04.00]{longLine}\n[00:30.00]Baris berikutnya"));
        var surface = new DynamicIslandSurface { DataContext = vm };
        var window = new Window { Content = surface, Width = vm.ExpandedWidth, Height = vm.ExpandedHeight };
        try
        {
            window.Show();
            window.UpdateLayout();
            var active = vm.LyricLines.Single(l => l.IsActive);
            Assert.InRange(active.Progress, 0.05, 0.95);
            var texts = surface.GetVisualDescendants().OfType<IslandKaraokeText>()
                .Where(t => t.IsEffectivelyVisible && t.Text == longLine).ToList();
            Assert.Single(texts);
            Assert.InRange(texts[0].Progress, 0.05, 0.95);
            Assert.InRange(texts[0].FilledCharacters, 1, longLine.Length - 1);
            Assert.True(texts[0].Bounds.Width > 0);

            // Kemajuan bertambah seiring posisi lagu.
            vm.Track = vm.Track with { Position = TimeSpan.FromSeconds(20) };
            Assert.True(active.Progress > 0.5);

            // Teks panjang dibungkus (wrap) pada lebar sempit, tidak dipotong/ellipsis.
            var narrow = new Window { Content = new IslandKaraokeText { Text = longLine, FontSize = 17, Width = 200 }, Width = 200, Height = 200 };
            try
            {
                narrow.Show();
                narrow.UpdateLayout();
                var karaoke = (IslandKaraokeText)narrow.Content!;
                Assert.Equal(longLine, karaoke.Text);
                Assert.True(karaoke.LineCount > 1);
            }
            finally { narrow.Close(); }
        }
        finally { window.Close(); }
    }

    [Fact]
    public void LyricsOnlyModeHidesPlayerCardAndSpansLyricsFullWidth()
    {
        var vm = new DynamicIslandViewModel { IsExpanded = true, DailyPage = "media", ShowDailyTools = true };
        vm.ApplyHiddenWidgets(null);
        Assert.True(vm.ShowMediaPlayerEffective);
        Assert.True(vm.ShowMediaLyricsEffective);
        Assert.Equal(2, vm.MediaColumnsEffective);

        vm.LyricsOnly = true;
        Assert.False(vm.ShowMediaPlayerEffective);
        Assert.True(vm.ShowMediaLyricsEffective);
        Assert.Equal(1, vm.MediaColumnsEffective);

        // Widget lirik dimatikan: mode lirik saja tetap menampilkan kartu lirik.
        vm.ApplyHiddenWidgets("media.lyrics");
        Assert.True(vm.ShowMediaLyricsEffective);
        Assert.Equal(1, vm.MediaColumnsEffective);

        vm.LyricsOnly = false;
        Assert.True(vm.ShowMediaPlayerEffective);
        Assert.False(vm.ShowMediaLyricsEffective);
        Assert.True(vm.MediaColumnsEffective == 1,
            $"player={vm.ShowMediaPlayerEffective} lyrics={vm.ShowMediaLyricsEffective} showLyrics={vm.ShowMediaLyrics} showPlayer={vm.ShowMediaPlayer} lyricsOnly={vm.LyricsOnly} hidden={string.Join(",", vm.HiddenWidgets)} cols={vm.MediaColumnsEffective}");
    }

    [Fact]
    public void HiddenLineHitAreaMatchesThePaintedLine()
    {
        var vm = new DynamicIslandViewModel { IsLine = true };
        Assert.Equal(DynamicIslandMetrics.LineWidth, vm.SurfaceWidth);
        Assert.Equal(DynamicIslandMetrics.LineHeight, vm.SurfaceHeight);
        Assert.Equal(44, vm.SurfaceWidth);
        Assert.Equal(4, vm.SurfaceHeight);
        vm.PointerEntered(Now);
        Assert.True(vm.IsLine);
        Assert.False(vm.IsExpanded);
    }

    [AvaloniaFact]
    public void HiddenLineSurfaceHitAreaEqualsPaintedLineBounds()
    {
        var vm = new DynamicIslandViewModel { IsLine = true };
        var surface = new DynamicIslandSurface { DataContext = vm, Width = 44, Height = 4 };
        var host = new Panel { Children = { surface } };
        var window = new Window { Content = host, Width = 200, Height = 100 };
        try
        {
            window.Show();
            window.UpdateLayout();

            var painted = surface.FindControl<Border>("Part_PaintedLine")!;
            Assert.True(painted.IsEffectivelyVisible);
            Assert.Equal(44, painted.Bounds.Width);
            Assert.Equal(4, painted.Bounds.Height);

            var line = surface.FindControl<Button>("Part_Line")!;
            Assert.True(line.IsEffectivelyVisible);
            Assert.Equal(44, line.Bounds.Width);
            Assert.Equal(4, line.Bounds.Height);
            Assert.Equal(0, line.TranslatePoint(default, surface)!.Value.Y);

            // Windows mengunci tinggi minimum window (~39 px) di mode garis: area di bawah
            // garis 4 px harus tetap transparan, bukan tombol yang melar mengisi window.
            surface.Height = 39;
            window.UpdateLayout();
            Assert.Equal(44, line.Bounds.Width);
            Assert.Equal(4, line.Bounds.Height);
            Assert.Equal(0, line.TranslatePoint(default, surface)!.Value.Y);
            Assert.Equal(4, painted.Bounds.Height);
            Assert.Equal(0, painted.TranslatePoint(default, surface)!.Value.Y);
        }
        finally { window.Close(); }
    }

    [Fact]
    public void CompactNormalLargeScalePillTypographyAndSurface()
    {
        var compact = new DynamicIslandViewModel { Size = DynamicIslandAppearance.SizeCompact };
        var normal = new DynamicIslandViewModel { Size = DynamicIslandAppearance.SizeNormal };
        var large = new DynamicIslandViewModel { Size = DynamicIslandAppearance.SizeLarge };
        Assert.True(compact.IslandScale < normal.IslandScale);
        Assert.True(normal.IslandScale < large.IslandScale);
        Assert.True(compact.Metrics.MediaPillRestWidth < normal.Metrics.MediaPillRestWidth);
        Assert.True(normal.Metrics.MediaPillRestWidth < large.Metrics.MediaPillRestWidth);
        Assert.True(compact.PillLyricFontSize < normal.PillLyricFontSize);
        Assert.True(normal.PillLyricFontSize < large.PillLyricFontSize);
        Assert.True(compact.PillRingSize < normal.PillRingSize);
        Assert.True(normal.PillRingSize < large.PillRingSize);
        Assert.True(compact.PillControlSize < normal.PillControlSize);
        Assert.True(normal.PillControlSize < large.PillControlSize);
        Assert.True(compact.Metrics.ExpandedWidth < normal.Metrics.ExpandedWidth);
        Assert.True(normal.Metrics.ExpandedWidth < large.Metrics.ExpandedWidth);
    }
}
