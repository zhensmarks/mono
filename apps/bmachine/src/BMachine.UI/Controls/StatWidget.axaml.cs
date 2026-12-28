using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using System;

namespace BMachine.UI.Controls;

public partial class StatWidget : UserControl
{
    public static readonly StyledProperty<string> ValueProperty =
        AvaloniaProperty.Register<StatWidget, string>(nameof(Value), "0");

    public static readonly StyledProperty<string> LabelProperty =
        AvaloniaProperty.Register<StatWidget, string>(nameof(Label));

    public static readonly StyledProperty<IBrush> ColorProperty =
        AvaloniaProperty.Register<StatWidget, IBrush>(nameof(Color), Brushes.Blue);
        
    public static readonly StyledProperty<double> PercentageProperty =
        AvaloniaProperty.Register<StatWidget, double>(nameof(Percentage), 0);
        
    public static readonly StyledProperty<Geometry> IconProperty =
        AvaloniaProperty.Register<StatWidget, Geometry>(nameof(Icon));
        
    public static readonly StyledProperty<bool> ShowIconProperty =
        AvaloniaProperty.Register<StatWidget, bool>(nameof(ShowIcon), true);

    public static readonly StyledProperty<bool> IsOnlineProperty =
        AvaloniaProperty.Register<StatWidget, bool>(nameof(IsOnline), true);

    public static readonly StyledProperty<System.Windows.Input.ICommand> CommandProperty =
        AvaloniaProperty.Register<StatWidget, System.Windows.Input.ICommand>(nameof(Command));

    public static readonly StyledProperty<System.Windows.Input.ICommand> WindowCommandProperty =
        AvaloniaProperty.Register<StatWidget, System.Windows.Input.ICommand>(nameof(WindowCommand));

    public System.Windows.Input.ICommand WindowCommand
    {
        get => GetValue(WindowCommandProperty);
        set => SetValue(WindowCommandProperty, value);
    }

    public System.Windows.Input.ICommand Command
    {
        get => GetValue(CommandProperty);
        set => SetValue(CommandProperty, value);
    }

    public string Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public string Label
    {
        get => GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public static readonly StyledProperty<string> SuffixProperty =
        AvaloniaProperty.Register<StatWidget, string>(nameof(Suffix), string.Empty);

    public string Suffix
    {
        get => GetValue(SuffixProperty);
        set => SetValue(SuffixProperty, value);
    }

    public IBrush Color
    {
        get => GetValue(ColorProperty);
        set => SetValue(ColorProperty, value);
    }
    
    public double Percentage
    {
        get => GetValue(PercentageProperty);
        set => SetValue(PercentageProperty, value);
    }
    
    public Geometry Icon
    {
        get => GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }
    
    public bool ShowIcon
    {
        get => GetValue(ShowIconProperty);
        set => SetValue(ShowIconProperty, value);
    }
    
    public bool IsOnline
    {
        get => GetValue(IsOnlineProperty);
        set => SetValue(IsOnlineProperty, value);
    }
    
    // Calculated property for Arc SweepAngle
    public double SweepAngle => Percentage * 360;

    public static readonly StyledProperty<double> GaugeRatioProperty =
        AvaloniaProperty.Register<StatWidget, double>(nameof(GaugeRatio), 0);
    public double GaugeRatio { get => GetValue(GaugeRatioProperty); set => SetValue(GaugeRatioProperty, value); }

    // Animation Duration Property
    public static readonly StyledProperty<TimeSpan> AnimationDurationProperty =
        AvaloniaProperty.Register<StatWidget, TimeSpan>(nameof(AnimationDuration), TimeSpan.FromSeconds(1.5));

    public TimeSpan AnimationDuration
    {
        get => GetValue(AnimationDurationProperty);
        set => SetValue(AnimationDurationProperty, value);
    }

    private Avalonia.Controls.Shapes.Arc? _progressArc;
    private TextBlock? _barValue;
    private TextBlock? _barSuffix;
    public static readonly StyledProperty<string> WidgetSurfaceProperty =
        AvaloniaProperty.Register<StatWidget,string>(nameof(WidgetSurface), "Outline");
    public string WidgetSurface { get => GetValue(WidgetSurfaceProperty); set => SetValue(WidgetSurfaceProperty,value); }

    public StatWidget()
    {
        InitializeComponent();

        Loaded += OnStatWidgetLoaded;
        SizeChanged += OnStatWidgetSizeChanged;
        
        // Update SweepAngle when Percentage changes
        PropertyChanged += (sender, e) => 
        {
            if (e.Property == WidgetSurfaceProperty)
            {
                UpdateBarTypography(Bounds.Size);
            }
            if (e.Property == PercentageProperty)
            {
                RaisePropertyChanged(SweepAngleProperty, 0, SweepAngle);
            }
            // Update Transition when AnimationDuration changes
            else if (e.Property == AnimationDurationProperty)
            {
                UpdateTransition();
            }
            // Update Boolean Helpers when DisplayMode changes
            else if (e.Property == DisplayModeProperty)
            {
                RaisePropertyChanged(IsBarModeProperty, !IsBarMode, IsBarMode);
                RaisePropertyChanged(IsCircularModeProperty, !IsCircularMode, IsCircularMode);
                UpdateBarTypography(Bounds.Size);
            }
        };
    }

    private void OnStatWidgetLoaded(object? sender, RoutedEventArgs e)
    {
        _barValue = this.FindControl<TextBlock>("PART_BarValue");
        _barSuffix = this.FindControl<TextBlock>("PART_BarSuffix");
        UpdateBarTypography(Bounds.Size);
    }

    private void OnStatWidgetSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        UpdateBarTypography(e.NewSize);
    }

    /// <summary>Scale bar-mode value/suffix with card size so 2K layouts don’t look empty.</summary>
    private void UpdateBarTypography(Size size)
    {
        if (!IsBarMode || size.Width <= 10 || size.Height <= 10) return;
        _barValue ??= this.FindControl<TextBlock>("PART_BarValue");
        _barSuffix ??= this.FindControl<TextBlock>("PART_BarSuffix");
        if (_barValue == null) return;

        var gauge = WidgetSurface == "Gauge";
        var compact = size.Height <= 220 && !gauge;
        double valueFont = Math.Clamp(Math.Min(size.Height * (compact ? .42 : .35), size.Width * (compact ? .30 : .25)), 16, 72);
        if (gauge) valueFont *= .62;
        var host = this.FindControl<StatValuePanel>("PART_BarHost");
        if (host != null)
        {
            // Keep the header and the arrow hit target aligned; compact the gap below them.
            host.VerticalAlignment = compact ? Avalonia.Layout.VerticalAlignment.Top : Avalonia.Layout.VerticalAlignment.Bottom;
            host.CenterValue = gauge;
            host.PreferredFontSize = valueFont;
        }
        var labelScale = Math.Clamp(Math.Min(size.Height * .35, size.Width * .25), 16, 72) * (gauge ? .62 : 1);
        double suffixFont = Math.Clamp(labelScale * (gauge ? .25 : .30), 11, 18);

        StatLabel.FontSize = Math.Clamp(labelScale * .25, 11, 16);
        if (_barSuffix != null)
            _barSuffix.FontSize = suffixFont;
    }
    
    protected override void OnApplyTemplate(Avalonia.Controls.Primitives.TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _progressArc = e.NameScope.Find<Avalonia.Controls.Shapes.Arc>("PART_ProgressArc");
        UpdateTransition();
    }

    private void UpdateTransition()
    {
        if (_progressArc == null) return;
        
        var transitions = new Avalonia.Animation.Transitions
        {
            new Avalonia.Animation.DoubleTransition
            {
                Property = Avalonia.Controls.Shapes.Arc.SweepAngleProperty,
                Duration = AnimationDuration
            }
        };
        _progressArc.Transitions = transitions;
    }
    
    public static readonly DirectProperty<StatWidget, double> SweepAngleProperty =
        AvaloniaProperty.RegisterDirect<StatWidget, double>(
            nameof(SweepAngle),
            o => o.SweepAngle);

    public static readonly StyledProperty<StatDisplayMode> DisplayModeProperty =
        AvaloniaProperty.Register<StatWidget, StatDisplayMode>(nameof(DisplayMode), StatDisplayMode.Circular);

    public StatDisplayMode DisplayMode
    {
        get => GetValue(DisplayModeProperty);
        set => SetValue(DisplayModeProperty, value);
    }

    public static readonly DirectProperty<StatWidget, bool> IsBarModeProperty =
        AvaloniaProperty.RegisterDirect<StatWidget, bool>(nameof(IsBarMode), o => o.IsBarMode);

    public bool IsBarMode => DisplayMode == StatDisplayMode.Bar;

    public static readonly DirectProperty<StatWidget, bool> IsCircularModeProperty =
        AvaloniaProperty.RegisterDirect<StatWidget, bool>(nameof(IsCircularMode), o => o.IsCircularMode);

    public bool IsCircularMode => DisplayMode == StatDisplayMode.Circular;
}

public enum StatDisplayMode
{
    Circular,
    Bar
}
