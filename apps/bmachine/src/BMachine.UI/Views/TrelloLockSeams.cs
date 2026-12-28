using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace BMachine.UI.Views;

/// <summary>Silent Mecha-Lock registration seams; the committed reorder owns the moving clamps.</summary>
public sealed class TrelloLockSeams : Control
{
    public TrelloLockSeams() => IsHitTestVisible = false;

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var ink = this.FindResource("SakugaInkBrush") as IBrush ?? Brushes.Black;
        var accent = this.FindResource("AccentColorBrush") as IBrush ?? ink;
        var pen = new Pen(ink, 1.5);
        double w = Bounds.Width, h = Bounds.Height;
        using var clip = context.PushClip(new Rect(Bounds.Size));
        foreach (int x in new[] {-1, 1})
        foreach (int y in new[] {-1, 1})
        {
            var p = new Point(x < 0 ? 2 : w - 2, y < 0 ? 2 : h - 2);
            context.DrawLine(pen, p, p + new Vector(-x * 9, 0));
            context.DrawLine(pen, p, p + new Vector(0, -y * 6));
            context.DrawLine(new Pen(accent, 1), p + new Vector(-x * 3, -y * 3), p + new Vector(-x * 6, -y * 3));
        }
    }
}
