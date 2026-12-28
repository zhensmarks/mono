using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Controls.Shapes;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BMachine.UI.Models;
using BMachine.UI.RegressionTests;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using SkiaSharp;
using Xunit;

namespace BMachine.UI.CompactPixelTests;

public class TrelloSakugaPolishTests
{
    private static void Flush(Window w) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); Dispatcher.UIThread.RunJobs(); }
    private static void Press(Window w, PhysicalKey key) { w.KeyPressQwerty(key, RawInputModifiers.None); w.KeyReleaseQwerty(key, RawInputModifiers.None); }
    private static uint[] Pixels(Window w, Rect crop)
    {
        using var bmp = new RenderTargetBitmap(new PixelSize((int)w.Bounds.Width, (int)w.Bounds.Height));
        bmp.Render(w);
        using var stream = new MemoryStream(); bmp.Save(stream); stream.Position = 0;
        using var pixels = SKBitmap.Decode(stream);
        return Enumerable.Range((int)crop.Y, (int)crop.Height).SelectMany(y =>
            Enumerable.Range((int)crop.X, (int)crop.Width).Select(x => (uint)pixels.GetPixel(x, y))).ToArray();
    }

    [AvaloniaFact]
    public async Task CommentSplitKeepsFrameAndLabelOnBothHovers()
    {
        var theme = await TestLicensedSakuga.CreateThemeAsync(); await theme.SetApplicationStyleAsync("Sakuga", false);
        var card = new TrelloCard { Id = "qa", Name = "Synthetic card" };
        var vm = new EditingCardListViewModel(new FakeDatabase()) { SelectedCard = card, IsDetailPanelOpen = true };
        var view = new CardDetailPanelHost { DataContext = vm };
        var w = new Window { Content = view, Width = 430, Height = 520 };
        try
        {
            w.Show(); Flush(w);
            var frame = view.FindControl<Border>("Part_CommentActionFrame")!;
            var segments = frame.GetVisualDescendants().OfType<Button>().ToArray();
            Assert.Equal(2, segments.Length);
            Assert.Same(vm.ShowCommentsCommand, segments[0].Command); Assert.Same(card, segments[0].CommandParameter);
            var origin = frame.TranslatePoint(default, w)!.Value;
            // Top edge, divider and label; exclude the bottom hover marker.
            var crop = new Rect(origin, new Size(frame.Bounds.Width, frame.Bounds.Height - 6));
            var idle = Pixels(w, crop);
            foreach (var segment in segments)
            {
                var point = segment.TranslatePoint(new Point(segment.Bounds.Width / 2, 12), w)!.Value;
                w.MouseMove(point); Flush(w);
                Assert.True(segment.IsPointerOver); Assert.True(frame.IsEffectivelyVisible);
                Assert.True(segment.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "SegmentMarker").IsVisible);
                var after = Pixels(w, crop);
                var changed = Enumerable.Range(0, idle.Length).Where(i => idle[i] != after[i]).ToArray();
                int width = (int)crop.Width;
                Assert.True(changed.Length == 0, $"Split hover changed {changed.Length} pixels; first changes: {string.Join(' ', changed.Take(12).Select(i => $"{i % width},{i / width}: {idle[i]:x8}->{after[i]:x8}"))}; {segment.Content}; {segment.Bounds}; marker={segment.GetVisualDescendants().OfType<Border>().FirstOrDefault(b => b.Name == "SegmentMarker")?.Bounds}");
            }
            Assert.True(segments[1].Focus(NavigationMethod.Tab)); Assert.True(segments[1].IsFocused);
            Assert.True(segments[1].GetVisualDescendants().OfType<Border>().Single(b => b.Name == "SegmentFocus").IsVisible);
            Assert.True(segments[0].Focus(NavigationMethod.Tab)); Press(w, PhysicalKey.Space); Flush(w);
            Assert.True(vm.IsCommentPanelOpen);
        }
        finally { w.Close(); await theme.SetApplicationStyleAsync("Default", false); }
    }

    [AvaloniaTheory]
    [InlineData(false)][InlineData(true)]
    public async Task PlainConnectionDotRemainsVisibleInEveryTheme(bool embedded)
    {
        var theme = await TestLicensedSakuga.CreateThemeAsync(); await theme.SetApplicationStyleAsync("Sakuga", false);
        var db = new FakeDatabase();
        var list = new EditingCardListViewModel(db) { IsOnline = false, StatusMessage = "Synthetic sync message" };
        var vm = new UnifiedTrelloViewModel(db, list, new RevisionCardListViewModel(db), new LateCardListViewModel(db)) { IsEmbedded = embedded };
        var view = new UnifiedTrelloView { DataContext = vm };
        var w = new Window { Content = view, Width = 960, Height = 450 };
        try
        {
            w.Show(); Flush(w);
            foreach (var style in new[] { "Sakuga", "Ink", "Default" })
            {
                await theme.SetApplicationStyleAsync(style, false); Flush(w);
                var dot = Assert.Single(view.GetVisualDescendants().OfType<Ellipse>(), e => e.Classes.Contains("trelloConnectionDot") && e.IsEffectivelyVisible);
                dot.Transitions = null;
                Assert.Equal(new Size(6, 6), dot.Bounds.Size);
                list.IsOnline = false; Flush(w);
                Assert.Equal("Status: Offline", ToolTip.GetTip(dot));
                var offline = Assert.IsAssignableFrom<ISolidColorBrush>(dot.Fill).Color;
                list.IsOnline = true; Flush(w);
                Assert.Equal("Status: Online", ToolTip.GetTip(dot));
                var online = Assert.IsAssignableFrom<ISolidColorBrush>(dot.Fill).Color;
                Assert.NotEqual(offline, online);
                list.IsRefreshing = true; Flush(w);
                Assert.Equal(online, Assert.IsAssignableFrom<ISolidColorBrush>(dot.Fill).Color);
                Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), x => x.IsEffectivelyVisible && x.Text == list.StatusMessage);
                Assert.DoesNotContain(view.GetVisualDescendants().OfType<Border>(), b => b.Classes.Contains("trelloAgentStatus"));
                list.IsRefreshing = false;
            }
        }
        finally { w.Close(); await theme.SetApplicationStyleAsync("Default", false); }
    }

    [AvaloniaTheory]
    [InlineData("Editing")][InlineData("Revision")][InlineData("Late")]
    public async Task MechaSlotPaintsAtTheActualDestinationWithOrWithoutMotion(string kind)
    {
        var theme = await TestLicensedSakuga.CreateThemeAsync(); await theme.SetApplicationStyleAsync("Sakuga", false);
        var db = new FakeDatabase();
        (BaseTrelloListViewModel, UserControl) pair = kind switch {
            "Editing" => (new EditingCardListViewModel(db), new EditingCardListView()),
            "Revision" => (new RevisionCardListViewModel(db), new RevisionCardListView()),
            _ => (new LateCardListViewModel(db), new LateCardListView()) };
        var (vm, view) = pair;
        view.Resources["BoolToColorConverter"] = new BMachine.UI.Converters.BoolToColorConverter(); view.DataContext = vm;
        var first = new TrelloCard { Id = "qa1", Name = "First", Pos = 1000 };
        var second = new TrelloCard { Id = "qa2", Name = "Second", Pos = 2000 };
        vm.Cards.Add(first); vm.Cards.Add(second);
        var w = new Window { Content = view, Width = 440, Height = 320 };
        try
        {
            w.Show(); Flush(w);
            foreach (var reduced in new[] { false, true })
            {
                Application.Current!.Resources["SakugaReducedMotion"] = reduced;
                Border Card(TrelloCard card) => view.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "CardContainer" && b.DataContext == card);
                var start = Card(first).TranslatePoint(new Point(85, 24), w)!.Value;
                var dest = Card(second).TranslatePoint(new Point(85, Card(second).Bounds.Height - 3), w)!.Value;
                w.MouseDown(start, MouseButton.Left); w.MouseMove(dest, RawInputModifiers.LeftMouseButton); Flush(w);
                var ghost = view.FindControl<Border>("Part_DragGhost")!;
                Assert.True(ghost.IsVisible); Assert.Same(first, vm.Cards[1]);
                Assert.False(view.FindControl<Border>("Part_DropLine")!.IsVisible);
                var slot = view.FindControl<Control>("Part_MechaSlot")!;
                Assert.True(slot.IsEffectivelyVisible); Assert.False(slot.IsHitTestVisible);
                var crop = new Rect(Card(first).TranslatePoint(new Point(-2, 0), w)!.Value, new Size(16, 15));
                var withSlot = Pixels(w, crop); slot.Opacity = 0; var withoutSlot = Pixels(w, crop); slot.ClearValue(Visual.OpacityProperty);
                Assert.False(withSlot.AsSpan().SequenceEqual(withoutSlot), "Brackets must paint at the translated card edge.");
                if (reduced) Assert.Equal(0, ((TransformGroup)ghost.RenderTransform!).Children.OfType<RotateTransform>().Single().Angle);
                Press(w, PhysicalKey.Escape); w.MouseUp(dest, MouseButton.Left); Flush(w);
                Assert.Same(first, vm.Cards[0]); Assert.False(ghost.IsVisible); Assert.Null(ghost.RenderTransform);
            }
        }
        finally { w.Close(); Application.Current!.Resources["SakugaReducedMotion"] = false; await theme.SetApplicationStyleAsync("Default", false); }
    }
}
