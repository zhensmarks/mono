using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using BMachine.UI.Controls;
using BMachine.UI.Services;

namespace BMachine.UI.Views.Controls;

// Real messages only: newest in slot zero, up to three cards like upstream Itano Circus.
public partial class NotifyStack : UserControl
{
    private const int Limit = 3, Lifetime = 3000;
    private readonly List<Card> _cards = new(Limit);
    private CancellationTokenSource? _expiry;
    private readonly Wake _wake;
    private static long Now => Environment.TickCount64;
    private bool Moving => Application.Current?.Resources["SakugaEnabled"] is true &&
        Application.Current.Resources["SakugaMotion"] as string == "Full" &&
        TopLevel.GetTopLevel(this) is not Window { WindowState: WindowState.Minimized } &&
        !SakugaMotionPolicy.IsReduced(Application.Current.Resources["SakugaReducedMotion"] is true);

    public NotifyStack()
    {
        InitializeComponent();
        _wake = new Wake(this) { IsHitTestVisible = false, ClipToBounds = true };
        LayoutRoot.Children.Insert(0, _wake);
    }

    // Draw a few samples from the actual flight path beneath the moving native card.
    // No free-running particles, full-window overlays or independent frame clocks.
    private sealed class Wake(NotifyStack stack) : Control
    {
        public override void Render(DrawingContext dc)
        {
            var smoke = this.FindResource("SakugaShadowBrush") as IBrush;
            var accent = this.FindResource("AccentColorBrush") as IBrush;
            foreach (var c in stack._cards)
            {
                if (c.Beat is null or "slide" || c.Button.TranslatePoint(default, this) is not { } pt) continue;
                var origin = pt - new Vector(c.Offset.X, c.Offset.Y);
                using var opacity = dc.PushOpacity(.68 * Math.Sin(Math.PI*c.Progress));
                for (int j=9;j>=1;j--)
                {
                    var trail = Flight(c, Math.Max(0, c.Progress-j*.032));
                    double radius=1+j*.44;
                    var p = origin + trail + new Vector(3-j*1.8, c.Button.Bounds.Height*.5 + 2*Math.Sin(j+c.Progress*10));
                    dc.DrawEllipse(j%3==0 ? accent : smoke, null, p, radius*1.5, radius);
                }
            }
        }
    }

    internal void Push(string message, ToastType severity)
    {
        var card = _cards.Find(c => !c.Leaving && c.Message == message && c.Severity == severity);
        if (card != null)
        {
            card.Count = Math.Min(999, card.Count + 1);
            card.CountText.Text = $"×{card.Count}";
            card.Deadline = Now + Lifetime;
            Describe(card);
            Cards.Children.Move(_cards.IndexOf(card), 0);
            _cards.Remove(card);
        }
        else
        {
            if (_cards.Count == Limit) Remove(_cards.FindLast(c => c.Leaving) ?? _cards[^1]);
            card = CreateCard(message, severity);
            Cards.Children.Insert(0, card.Button);
        }
        _cards.Insert(0, card);
        IsVisible = true;
        ClearButton.IsVisible = _cards.Count > 1;
        if (Moving)
        {
            for (int i = 0; i < _cards.Count; i++)
                if (!_cards[i].Leaving) Begin(_cards[i], i == 0 ? "hyururu" : "slide");
        }
        ArmExpiry();
    }

    private sealed class Card(string message, ToastType severity)
    {
        internal readonly string Message = message;
        internal readonly ToastType Severity = severity;
        internal readonly Button Button = new() { Classes = { "notifyCard" } };
        internal readonly TextBlock CountText = new() { VerticalAlignment = VerticalAlignment.Center };
        internal readonly PathIcon Mark = new() { Width = 20, Height = 16, VerticalAlignment = VerticalAlignment.Center };
        internal Geometry? Icon;
        internal long Deadline = Now + Lifetime, Start;
        internal int Count = 1, Lane;
        internal double Progress;
        internal string? Beat;
        internal bool Leaving;
        internal readonly TranslateTransform Offset = new();
    }

    private Card CreateCard(string message, ToastType severity)
    {
        var c = new Card(message, severity);
        var (shape, color) = severity switch {
            ToastType.Error => ("IconAlertCircle", "AccentLateBrush"), ToastType.Warning => ("IconAlertTriangle", "AccentOrangeBrush"),
            ToastType.Success => ("IconCheck", "AccentPointsBrush"), _ => ("IconInfoCircle", "AccentBlueBrush") };
        c.Mark.Data = c.Icon = this.FindResource(shape) as Geometry;
        c.Mark.Foreground = this.FindResource(color) as IBrush;
        var label = new TextBlock { Text = message, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap,
            MaxLines = 3, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetLiveSetting(label, severity == ToastType.Error ? AutomationLiveSetting.Assertive : AutomationLiveSetting.Polite);
        var close = new PathIcon { Width = 11, Height = 11, Data = this.FindResource("IconX") as Geometry };
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"), ColumnSpacing = 7 };
        grid.Children.Add(c.Mark); grid.Children.Add(label); grid.Children.Add(c.CountText); grid.Children.Add(close);
        Grid.SetColumn(label,1); Grid.SetColumn(c.CountText,2); Grid.SetColumn(close,3);
        c.Button.Content = grid; c.Button.RenderTransform = c.Offset;
        ToolTip.SetTip(c.Button, message); Describe(c);
        c.Button.Click += (_, _) => Dismiss(c, "bon");
        c.Button.PropertyChanged += (_, e) => {
            if ((e.Property == IsPointerOverProperty || e.Property == IsKeyboardFocusWithinProperty) && _cards.Contains(c))
            { c.Deadline = Now + Lifetime; ArmExpiry(); }
        };
        return c;
    }

    private static void Describe(Card c) => AutomationProperties.SetName(c.Button,
        $"Dismiss {c.Severity}: {c.Message}" + (c.Count > 1 ? $", {c.Count} occurrences" : ""));

    private void ClearAll(object? sender, RoutedEventArgs e)
    {
        foreach (var c in _cards.ToArray()) Dismiss(c,"shubaba");
    }
    private void Dismiss(Card c, string beat)
    {
        if (c.Leaving) return;
        c.Leaving = true; c.Button.IsEnabled = false;
        c.Lane = _cards.IndexOf(c);
        if (Moving) Begin(c, beat); else Remove(c);
        ArmExpiry();
    }
    private void Begin(Card c, string beat)
    {
        c.Start = Now; c.Beat = beat;
        c.Mark.Data = beat == "slide" ? c.Icon : SakugaFxHost.Word(beat);
        Position(c, 0); SakugaScheduler.Add(Frame);
    }
    private static Vector Flight(Card c, double t)
    {
        // Scaled corkscrew approach / launch, exact zero-offset handoff; siblings glide down.
        if (!c.Leaving && t >= 1) return default;
        double remaining = 1-t, wave = Math.Sin(3*Math.PI*t)*Math.Sin(Math.PI*t);
        double x = c.Leaving ? (c.Beat == "shubaba" ? 42*(c.Lane-1) : 48)*t*t : c.Beat == "slide" ? 0 : -48*remaining*remaining;
        double y = c.Leaving ? -(15+c.Lane*4)*t+5*wave : c.Beat == "slide" ? -22*remaining*remaining : 10*remaining+6*wave;
        return new Vector(x,y);
    }
    private void Position(Card c, double t)
    {
        var offset = Flight(c,t);
        c.Offset.X=offset.X; c.Offset.Y=offset.Y; c.Progress=t;
        _wake.InvalidateVisual();
        c.Button.Opacity = c.Leaving ? 1-t : 1;
    }
    private void Frame()
    {
        bool active = false, moving = Moving;
        for (int i=_cards.Count-1;i>=0;i--)
        {
            var c=_cards[i]; if (c.Beat == null) continue;
            double t = moving ? Math.Clamp((Now-c.Start)/280d,0,1) : 1;
            Position(c,t);
            if (t<1) { active = true; continue; }
            c.Beat=null; c.Mark.Data=c.Icon;
            if (c.Leaving) Remove(c);
        }
        if (!active) SakugaScheduler.Remove(Frame);
    }
    private void Remove(Card c)
    {
        _cards.Remove(c); Cards.Children.Remove(c.Button);
        ClearButton.IsVisible = _cards.Count > 1;
        IsVisible = _cards.Count != 0;
        if (_cards.Count == 0) SakugaScheduler.Remove(Frame);
    }
    private static bool CanExpire(Card c) => !c.Leaving && !c.Button.IsPointerOver && !c.Button.IsKeyboardFocusWithin;
    private void ArmExpiry()
    {
        _expiry?.Cancel(); _expiry?.Dispose(); _expiry=null;
        long next = long.MaxValue;
        foreach (var c in _cards) if (CanExpire(c)) next=Math.Min(next,c.Deadline);
        if (next == long.MaxValue) return;
        _expiry = new(); _ = ExpireAfter((int)Math.Clamp(next-Now,1,Lifetime), _expiry.Token);
    }
    private async Task ExpireAfter(int delay, CancellationToken token)
    {
        try { await Task.Delay(delay,token); } catch (OperationCanceledException) { return; }
        if (token.IsCancellationRequested) return;
        for (int i=_cards.Count-1;i>=0;i--) if (CanExpire(_cards[i]) && _cards[i].Deadline<=Now) Remove(_cards[i]);
        ArmExpiry();
    }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _cards.Clear(); Cards.Children.Clear(); ArmExpiry(); SakugaScheduler.Remove(Frame);
        base.OnDetachedFromVisualTree(e);
    }
}