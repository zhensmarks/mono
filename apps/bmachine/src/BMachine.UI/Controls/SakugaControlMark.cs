using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;

namespace BMachine.UI.Controls;

/// <summary>Decoration inside a native checkbox or Switch template; owns no input.</summary>
public sealed class SakugaControlMark : Control
{
    private ToggleButton? _owner;
    private readonly Stopwatch _clock = new();
    private bool Painted => _owner is not CheckBox;
    public SakugaControlMark() => IsHitTestVisible = false;
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _owner = TemplatedParent as ToggleButton;
        if (_owner != null) _owner.PropertyChanged += Changed;
    }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_owner != null) _owner.PropertyChanged -= Changed;
        Stop(); _owner = null; base.OnDetachedFromVisualTree(e);
    }
    private void Changed(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != ToggleButton.IsCheckedProperty || _owner == null) return;
        if (SakugaControlBeat.Allowed(_owner)) { _clock.Restart(); SakugaScheduler.Add(Tick); }
        else Stop();
        if (_owner is CheckBox && _owner.IsChecked == true) SakugaControlBeat.Word(_owner, "zuza");
        InvalidateVisual();
    }
    private void Stop() { _clock.Reset(); SakugaScheduler.Remove(Tick); }
    private void Tick()
    {
        if (_owner == null || !SakugaControlBeat.Allowed(_owner) || _clock.Elapsed.TotalSeconds >= (Painted ? _owner.IsChecked == true ? 1.4 : 11d/30 : .32)) Stop();
        InvalidateVisual();
    }
    internal int Frame => _clock.IsRunning ? SakugaToggleVisual.SequenceFrame(_owner?.IsChecked == true,_clock.Elapsed.TotalSeconds) : _owner?.IsChecked == true ? 42 : 0;
    public override void Render(DrawingContext dc)
    {
        if (_owner == null) return;
        var w = Bounds.Width; var h = Bounds.Height;
        if (Painted)
        {
            SakugaToggleVisual.DrawPaintedFrame(dc, Frame, new Rect(0, 0, w, h), TopLevel.GetTopLevel(this)?.RenderScaling ?? 1);
            return;
        }
        var ink = this.FindResource("SakugaInkBrush") as IBrush ?? Brushes.Black;
        var paper = this.FindResource("SakugaPaperBrush") as IBrush ?? Brushes.White;
        var accent = this.FindResource("AccentColorBrush") as IBrush ?? ink;
        double phase=_clock.IsRunning ? Math.Clamp(_clock.Elapsed.TotalSeconds/.32,0,1) : 1;
        double squash=1-.25*Math.Exp(-5*phase)*Math.Cos(9*phase)*(1-phase);
        using var spring=dc.PushTransform(Matrix.CreateScale(squash,squash)*Matrix.CreateTranslation(w*(1-squash)/2,h*(1-squash)/2));
        var box = new Rect(1,1,w-4,h-4);
        dc.DrawRectangle(ink,null,box.Translate(new Vector(2,2)),3,3);
        dc.DrawRectangle(paper,new Pen(ink,1.6),box,3,3);
        var pen = new Pen(accent,2.3,lineCap:PenLineCap.Round);
        if (_owner.IsChecked == null) dc.DrawLine(pen,new Point(4,h*.45),new Point(w-6,h*.45));
        if (_owner.IsChecked != true) {
            if (_clock.IsRunning && _owner.IsChecked == false) {
                using var fade=dc.PushOpacity(1-phase);
                for (int i=0;i<3;i++) dc.DrawEllipse(paper,new Pen(ink,1),new Point(w*.48+(i-1)*(4+phase*6),h*.44-phase*(5+i*2)),1+2*phase,1+2*phase);
            }
            return;
        }
        var a = new Point(w*.19,h*.47); var b = new Point(w*.40,h*.68); var z = new Point(w*.78,h*.22);
        double p = _clock.IsRunning ? Math.Clamp((_clock.Elapsed.TotalSeconds-.08)/.24,0,1) : 1;
        dc.DrawLine(pen,a,a+(b-a)*Math.Min(1,p*3));
        if (p>1d/3) dc.DrawLine(pen,b,b+(z-b)*((p-1d/3)*1.5));
    }
}
