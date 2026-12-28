using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace BMachine.UI.Controls;

/// <summary>Budget decorative vertical padding, not hit-target height. The template
/// still owns clipping/scrolling, so long editable text and selection remain native.</summary>
public sealed class SakugaTextPadding : IMultiValueConverter
{
    public static SakugaTextPadding Instance { get; } = new();

    public object Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
    {
        if (values.Count < 7 || values[0] is not Thickness padding || values[1] is not Rect bounds ||
            values[2] is not Thickness border || values[3] is not FontFamily family ||
            values[4] is not double size || values[5] is not FontStyle style || values[6] is not FontWeight weight)
            return BindingOperations.DoNothing;
        if (bounds.Height <= 0) return padding;
        var typeface = new Typeface(family, style, weight);
        // Use this face's real line metrics (including ascenders/descenders), never
        // FontSize as a proxy for the line box. Italic side bearings stay inside
        // the caller's horizontal padding, which is intentionally not reduced.
        var metrics = typeface.GlyphTypeface.Metrics;
        var line = (metrics.Descent - metrics.Ascent + metrics.LineGap) * size / metrics.DesignEmHeight;
        var budget = Math.Max(0, bounds.Height - border.Top - border.Bottom - Math.Ceiling(line));
        var requested = padding.Top + padding.Bottom;
        if (requested <= budget || requested <= 0) return padding;
        var ratio = budget / requested;
        return new Thickness(padding.Left, padding.Top * ratio, padding.Right, padding.Bottom * ratio);
    }
}
