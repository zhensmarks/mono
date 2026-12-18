using System;
using Avalonia;
using Avalonia.Controls;

namespace BMachine.UI.Controls;

/// <summary>Fits the number, not the unit or the gap; aligns actual font baselines.</summary>
public sealed class StatValuePanel : Panel
{
    public static readonly StyledProperty<double> PreferredFontSizeProperty =
        AvaloniaProperty.Register<StatValuePanel, double>(nameof(PreferredFontSize), 28);
    public static readonly StyledProperty<bool> CenterValueProperty =
        AvaloniaProperty.Register<StatValuePanel, bool>(nameof(CenterValue));
    public double PreferredFontSize { get => GetValue(PreferredFontSizeProperty); set => SetValue(PreferredFontSizeProperty, value); }
    public bool CenterValue { get => GetValue(CenterValueProperty); set => SetValue(CenterValueProperty, value); }
    private double _baseline;
    private const double Gap = 6;

    static StatValuePanel()
    {
        AffectsMeasure<StatValuePanel>(PreferredFontSizeProperty);
        AffectsArrange<StatValuePanel>(CenterValueProperty);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (Children.Count != 2 || Children[0] is not TextBlock number || Children[1] is not TextBlock unit)
            return default;
        unit.Measure(Size.Infinity);
        var gap = unit.IsVisible ? Gap : 0;
        var unitWidth = unit.IsVisible ? unit.DesiredSize.Width : 0;
        var room = Math.Max(1, availableSize.Width - unitWidth - gap);
        number.FontSize = PreferredFontSize;
        number.Measure(Size.Infinity);
        if (number.DesiredSize.Width > room)
        {
            // Preserve every digit without shrinking CARD and its deliberate breathing space.
            number.FontSize = Math.Max(1, PreferredFontSize * room / number.DesiredSize.Width);
            number.Measure(Size.Infinity);
        }
        _baseline = Math.Max(number.TextLayout.TextLines[0].Baseline,
            unit.IsVisible ? unit.TextLayout.TextLines[0].Baseline : 0);
        var descent = Math.Max(number.DesiredSize.Height - number.TextLayout.TextLines[0].Baseline,
            unit.IsVisible ? unit.DesiredSize.Height - unit.TextLayout.TextLines[0].Baseline : 0);
        return new Size(number.DesiredSize.Width + gap + unitWidth, _baseline + descent);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (Children.Count != 2 || Children[0] is not TextBlock number || Children[1] is not TextBlock unit)
            return finalSize;
        var total = number.DesiredSize.Width + (unit.IsVisible ? Gap + unit.DesiredSize.Width : 0);
        var x = CenterValue ? Math.Max(0, (finalSize.Width - total) / 2) : 0;
        number.Arrange(new Rect(x, _baseline - number.TextLayout.TextLines[0].Baseline,
            number.DesiredSize.Width, number.DesiredSize.Height));
        if (unit.IsVisible)
            unit.Arrange(new Rect(x + number.DesiredSize.Width + Gap,
                _baseline - unit.TextLayout.TextLines[0].Baseline, unit.DesiredSize.Width, unit.DesiredSize.Height));
        return finalSize;
    }
}
