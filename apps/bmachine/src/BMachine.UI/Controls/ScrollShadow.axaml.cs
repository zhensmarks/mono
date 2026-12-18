using Avalonia;
using Avalonia.Controls;
using Avalonia.Animation;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace BMachine.UI.Controls;

/// <summary>
/// Pembungkus ScrollViewer dengan fade/shadow atas-bawah otomatis saat konten
/// masih bisa digulir ke arah tersebut. Turunan Grid: Child + dua cue overlay.
/// </summary>
public class ScrollShadow : Grid
{
    public static readonly StyledProperty<Control?> ChildProperty =
        AvaloniaProperty.Register<ScrollShadow, Control?>(nameof(Child));

    public Control? Child
    {
        get => GetValue(ChildProperty);
        set => SetValue(ChildProperty, value);
    }

    private ScrollViewer? _scroll;
    private readonly Border _topCue;
    private readonly Border _bottomCue;

    public ScrollShadow()
    {
        ClipToBounds = true;
        _topCue = CreateCue(top: true);
        _bottomCue = CreateCue(top: false);
        Children.Add(_topCue);
        Children.Add(_bottomCue);
    }

    private static Border CreateCue(bool top)
    {
        var transparent = Color.FromArgb(0, 0, 0, 0);
        var middle = Color.FromArgb(0x14, 0, 0, 0);
        var edge = Color.FromArgb(0x40, 0, 0, 0);
        var brush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(top ? edge : transparent, 0),
                new GradientStop(middle, top ? 0.32 : 0.68),
                new GradientStop(top ? transparent : edge, 1),
            }
        };
        var transitions = new Transitions();
        transitions.Add(new DoubleTransition
        {
            Property = OpacityProperty,
            Duration = TimeSpan.FromMilliseconds(160),
        });
        var border = new Border
        {
            Transitions = transitions,
            Height = 12,
            VerticalAlignment = top ? Avalonia.Layout.VerticalAlignment.Top : Avalonia.Layout.VerticalAlignment.Bottom,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
            IsHitTestVisible = false,
            Opacity = 0,
            Background = brush,
            ZIndex = 20,
        };
        return border;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ChildProperty)
        {
            if (change.OldValue is Control oldChild) Children.Remove(oldChild);
            if (change.NewValue is Control newChild)
            {
                Children.Insert(0, newChild);
                newChild.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch;
                newChild.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Stretch;
            }
            Dispatcher.UIThread.Post(Hook, DispatcherPriority.Loaded);
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Dispatcher.UIThread.Post(Hook, DispatcherPriority.Loaded);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Detach();
        base.OnDetachedFromVisualTree(e);
    }

    private void Hook()
    {
        Detach();
        if (Child == null) { UpdateCues(); return; }
        _scroll = Child as ScrollViewer ?? Child.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
        if (_scroll == null) { UpdateCues(); return; }
        _scroll.PropertyChanged += OnScrollPropertyChanged;
        _scroll.SizeChanged += OnScrollSizeChanged;
        UpdateCues();
    }

    private void Detach()
    {
        if (_scroll != null)
        {
            _scroll.PropertyChanged -= OnScrollPropertyChanged;
            _scroll.SizeChanged -= OnScrollSizeChanged;
        }
        _scroll = null;
    }

    private void OnScrollPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == ScrollViewer.OffsetProperty || e.Property == ScrollViewer.ExtentProperty || e.Property == ScrollViewer.ViewportProperty)
            UpdateCues();
    }

    private void OnScrollSizeChanged(object? sender, SizeChangedEventArgs e) => UpdateCues();

    private void UpdateCues()
    {
        if (_scroll == null)
        {
            _topCue.Opacity = 0;
            _bottomCue.Opacity = 0;
            return;
        }
        double max = Math.Max(0, _scroll.Extent.Height - _scroll.Viewport.Height);
        if (max <= 0.5)
        {
            _topCue.Opacity = 0;
            _bottomCue.Opacity = 0;
            return;
        }
        const double fadeDistance = 28.0;
        _topCue.Opacity = Math.Clamp(_scroll.Offset.Y / fadeDistance, 0, 1);
        _bottomCue.Opacity = Math.Clamp((max - _scroll.Offset.Y) / fadeDistance, 0, 1);
    }
}
