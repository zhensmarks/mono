using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;

namespace BMachine.UI.Views;

/// <summary>
/// Keeps the Log Panel tab slots equal while removing hidden Explorer/Doc slots
/// from the layout instead of leaving blank columns behind.
/// </summary>
public static class PanelNavigationLayout
{
    public const int ColumnCount = 6;

    public static GridLength[] GetColumnWidths(bool explorerVisible, bool docVisible, bool masterVisible = true, bool toneVisible = true)
    {
        var tab = new GridLength(1, GridUnitType.Star);
        var collapsed = new GridLength(0);

        return
        [
            explorerVisible ? GridLength.Auto : collapsed,
            explorerVisible ? GridLength.Auto : collapsed,
            tab,
            masterVisible ? tab : collapsed,
            docVisible ? tab : collapsed,
            toneVisible ? tab : collapsed
        ];
    }
}

/// <summary>
/// Allocate measured label widths before sharing spare space. At the supported
/// 180-DIP sidebar minimum, balance two rows rather than making MASTER unreadable.
/// Grid inheritance preserves the named-grid and visibility-column policy.
/// </summary>
public sealed class PanelNavigationGrid : Grid
{
    private const double RowGap = 4;

    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (var child in Children.Where(c => c.IsVisible))
            child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var rows = Rows(availableSize.Width);
        return new Size(rows.Count == 0 ? 0 : rows.Max(r => r.Sum(c => c.DesiredSize.Width)),
            rows.Sum(r => r.Max(c => c.DesiredSize.Height)) + Math.Max(0, rows.Count - 1) * RowGap);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double y = 0;
        foreach (var row in Rows(finalSize.Width))
        {
            var height = row.Max(c => c.DesiredSize.Height);
            var maxDesired = row.Max(c => c.DesiredSize.Width);
            var canShareEqually = row.Count == 0 || finalSize.Width / row.Count >= maxDesired + 4;
            if (canShareEqually)
            {
                // Equal slots when every label fits without down-scaling.
                var uniform = finalSize.Width / row.Count;
                for (var i = 0; i < row.Count; i++)
                {
                    var start = Math.Round(i * uniform);
                    var end = i == row.Count - 1 ? Math.Round(finalSize.Width) : Math.Round((i + 1) * uniform);
                    row[i].Arrange(new Rect(start, y, end - start, height));
                }
            }
            else
            {
                var elastic = row.Count(IsTextTab);
                var spare = Math.Max(0, finalSize.Width - row.Sum(c => c.DesiredSize.Width));
                double x = 0;
                foreach (var child in row)
                {
                    var width = child.DesiredSize.Width + (IsTextTab(child) && elastic > 0 ? spare / elastic : 0);
                    var start = Math.Round(x);
                    child.Arrange(new Rect(start, y, Math.Round(x + width) - start, height));
                    x += width;
                }
            }
            y += height + RowGap;
        }
        return finalSize;
    }

    private static bool IsTextTab(Control control) => control is RadioButton && !control.Classes.Contains("navIconTab");

    private List<List<Control>> Rows(double width)
    {
        var items = Children.Where(c => c.IsVisible).ToList();
        if (items.Count == 0) return new();
        var total = items.Sum(c => c.DesiredSize.Width);
        if (total <= width || !double.IsFinite(width)) return new() { items };

        // Balanced contiguous split; keep Explorer and its divider together.
        int split = -1;
        double left = 0, best = double.PositiveInfinity;
        for (int i = 1; i < items.Count; i++)
        {
            left += items[i - 1].DesiredSize.Width;
            if (items[i] is Border) continue;
            var largest = Math.Max(left, total - left);
            if (largest <= width && largest < best) { best = largest; split = i; }
        }
        if (split > 0) return new() { items.GetRange(0, split), items.GetRange(split, items.Count - split) };

        // Defensive fallback for future labels or widths below the supported floor.
        var rows = new List<List<Control>> { new() };
        double used = 0;
        foreach (var item in items)
        {
            if (used + item.DesiredSize.Width > width && rows[^1].Count > 0 && item is not Border)
            { rows.Add(new()); used = 0; }
            rows[^1].Add(item); used += item.DesiredSize.Width;
        }
        return rows;
    }
}
