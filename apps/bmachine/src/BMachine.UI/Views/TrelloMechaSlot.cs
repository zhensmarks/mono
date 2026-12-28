using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.VisualTree;
using Avalonia.Media;

namespace BMachine.UI.Views;

/// <summary>Four square-ended registration brackets adapted from Sakuga VFX sortable/sortable.js.</summary>
public sealed class TrelloMechaSlot : Control
{
    private Rect? _slot;
    private Rect _viewport;

    public TrelloMechaSlot() => IsHitTestVisible = false;

    internal void Follow(Border? target, Border legacyLine, Grid root)
    {
        var legacyPoint = !TrelloSakugaBeat.Active ? target?.TranslatePoint(default, root) : null;
        legacyLine.IsVisible = legacyPoint.HasValue;
        if (legacyPoint is { } pointOnRoot)
            legacyLine.Margin = new Thickness(6, pointOnRoot.Y - 3, 6, 0);
        if (target == null || !TrelloSakugaBeat.Active)
        {
            SetSlot(null);
            return;
        }

        var viewport = target.FindAncestorOfType<ScrollContentPresenter>() as Control ?? root;
        if (target.TranslatePoint(default, this) is { } point && viewport.TranslatePoint(default, this) is { } viewportOrigin)
            SetSlot(new Rect(point, target.Bounds.Size).Inflate(1), new Rect(viewportOrigin, viewport.Bounds.Size));
        else
            SetSlot(null);
    }

    private void SetSlot(Rect? slot, Rect viewport = default)
    {
        if (_slot == slot && _viewport == viewport) return;
        _slot = slot;
        _viewport = viewport;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (_slot is not { } slot || !slot.Intersects(_viewport)) return;
        var brush = this.FindResource("AccentColorBrush") as IBrush ?? Brushes.DeepPink;
        var pen = new Pen(brush, 3, lineCap: PenLineCap.Square);
        using var clip = context.PushClip(_viewport);
        DrawCorner(slot.TopLeft, 1, 1);
        DrawCorner(slot.TopRight, -1, 1);
        DrawCorner(slot.BottomLeft, 1, -1);
        DrawCorner(slot.BottomRight, -1, -1);

        void DrawCorner(Point point, int x, int y)
        {
            context.DrawLine(pen, point, point + new Vector(x * 11, 0));
            context.DrawLine(pen, point, point + new Vector(0, y * 10));
        }
    }
}
