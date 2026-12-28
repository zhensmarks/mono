using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace BMachine.UI.Controls;

/// <summary>Quiet, one-line lyric marquee that reveals the full cue without ellipsis.</summary>
public sealed class DynamicIslandMarquee : Grid
{
    public static readonly StyledProperty<string?> TextProperty =
        AvaloniaProperty.Register<DynamicIslandMarquee, string?>(nameof(Text));
    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        TextBlock.ForegroundProperty.AddOwner<DynamicIslandMarquee>();
    public static readonly StyledProperty<double> FontSizeProperty =
        TextBlock.FontSizeProperty.AddOwner<DynamicIslandMarquee>();
    public static readonly StyledProperty<FontWeight> FontWeightProperty =
        TextBlock.FontWeightProperty.AddOwner<DynamicIslandMarquee>();

    private const double Gap = 40;
    private const double Speed = 27;
    private readonly StackPanel _track = new() { Orientation = Orientation.Horizontal, Spacing = Gap };
    private readonly TextBlock _first = CreateLine();
    private readonly TextBlock _second = CreateLine();
    private readonly TranslateTransform _translate = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private DateTime _lastTick;
    private DateTime _startAfter;
    private double _lineWidth;

    public DynamicIslandMarquee()
    {
        ClipToBounds = true;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Center;
        _track.RenderTransform = _translate;
        _track.Children.Add(_first);
        _track.Children.Add(_second);
        Children.Add(_track);
        _timer.Tick += (_, _) => Advance();
        BoundsProperty.Changed.AddClassHandler<DynamicIslandMarquee>((view, _) => view.MeasureText());
    }

    public string? Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public new IBrush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    public new double FontSize { get => GetValue(FontSizeProperty); set => SetValue(FontSizeProperty, value); }
    public new FontWeight FontWeight { get => GetValue(FontWeightProperty); set => SetValue(FontWeightProperty, value); }

    static DynamicIslandMarquee()
    {
        IsVisibleProperty.Changed.AddClassHandler<DynamicIslandMarquee>((view, _) => view.UpdateTimer());
        TextProperty.Changed.AddClassHandler<DynamicIslandMarquee>((view, _) => view.ApplyText());
        ForegroundProperty.Changed.AddClassHandler<DynamicIslandMarquee>((view, _) => view.ApplyAppearance());
        FontSizeProperty.Changed.AddClassHandler<DynamicIslandMarquee>((view, _) => view.ApplyAppearance());
        FontWeightProperty.Changed.AddClassHandler<DynamicIslandMarquee>((view, _) => view.ApplyAppearance());
    }

    private static TextBlock CreateLine() => new()
    {
        TextWrapping = TextWrapping.NoWrap,
        TextTrimming = TextTrimming.None,
        VerticalAlignment = VerticalAlignment.Center
    };

    public bool IsOverflowing => _lineWidth > Bounds.Width + 2 && Bounds.Width > 0;

    private void ApplyText()
    {
        _first.Text = Text ?? string.Empty;
        _second.Text = Text ?? string.Empty;
        _translate.X = 0;
        _startAfter = DateTime.Now.AddMilliseconds(600);
        MeasureText();
    }

    private void ApplyAppearance()
    {
        _first.Foreground = Foreground;
        _second.Foreground = Foreground;
        _first.FontSize = _second.FontSize = FontSize;
        _first.FontWeight = _second.FontWeight = FontWeight;
        MeasureText();
    }

    private void MeasureText()
    {
        if (_first.Text is null || Bounds.Width <= 0) { _lineWidth = 0; UpdateTimer(); return; }
        _first.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        _lineWidth = _first.DesiredSize.Width;
        _second.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        UpdateTimer();
    }

    private void UpdateTimer()
    {
        var isOverflowing = _lineWidth > Bounds.Width + 2 && Bounds.Width > 0;
        _second.IsVisible = isOverflowing;
        _track.Spacing = isOverflowing ? Gap : 0;
        var shouldRun = IsVisible && isOverflowing;
        if (shouldRun)
        {
            if (!_timer.IsEnabled) { _lastTick = DateTime.Now; _timer.Start(); }
        }
        else
        {
            _timer.Stop();
            _translate.X = 0;
        }
    }

    private void Advance()
    {
        if (DateTime.Now < _startAfter) return;
        var now = DateTime.Now;
        var elapsed = Math.Clamp((now - _lastTick).TotalSeconds, 0, .1);
        _lastTick = now;
        var travel = _lineWidth + Gap;
        if (travel <= 0) return;
        var next = _translate.X - Speed * elapsed;
        if (-next >= travel) { next += travel; _startAfter = now.AddMilliseconds(550); }
        _translate.X = next;
    }
}
