using System;
using Avalonia;
using Avalonia.Controls;

namespace BMachine.UI.Views;

/// <summary>
/// Uniform launcher rows fill the viewport when they fit (DESIGN_SYSTEM §29).
/// An incomplete row shares its width between the items that exist, without dummy cells.
/// </summary>
public sealed class LauncherTilePanel : Panel
{
    public static readonly StyledProperty<int> ColumnsProperty =
        AvaloniaProperty.Register<LauncherTilePanel, int>(nameof(Columns), 2, coerce: (_, value) => Math.Max(1, value));

    public int Columns { get => GetValue(ColumnsProperty); set => SetValue(ColumnsProperty, value); }

    static LauncherTilePanel() => AffectsMeasure<LauncherTilePanel>(ColumnsProperty);

    protected override Size MeasureOverride(Size availableSize)
    {
        var count = Children.Count;
        if (count == 0) return default;

        var columns = Columns;
        var rows = (count + columns - 1) / columns;
        var rowHeight = 0d;
        var widestSlot = 0d;
        for (var first = 0; first < count; first += columns)
        {
            var inRow = Math.Min(columns, count - first);
            var slot = new Size(availableSize.Width / inRow, double.PositiveInfinity);
            for (var j = 0; j < inRow; j++)
            {
                var child = Children[first + j];
                child.Measure(slot);
                rowHeight = Math.Max(rowHeight, child.DesiredSize.Height);
                widestSlot = Math.Max(widestSlot, child.DesiredSize.Width);
            }
        }

        var width = double.IsInfinity(availableSize.Width) ? widestSlot * Math.Min(count, columns) : availableSize.Width;
        return new Size(width, rowHeight * rows);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var count = Children.Count;
        if (count == 0) return finalSize;

        var columns = Columns;
        var rows = (count + columns - 1) / columns;
        var rowHeight = finalSize.Height / rows;
        foreach (var child in Children) rowHeight = Math.Max(rowHeight, child.DesiredSize.Height);

        for (var row = 0; row < rows; row++)
        {
            var first = row * columns;
            var inRow = Math.Min(columns, count - first);
            var width = finalSize.Width / inRow;
            for (var j = 0; j < inRow; j++)
                Children[first + j].Arrange(new Rect(j * width, row * rowHeight, width, rowHeight));
        }

        return new Size(finalSize.Width, rowHeight * rows);
    }
}
