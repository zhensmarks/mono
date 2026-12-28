using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
namespace BMachine.UI.Controls;
/// <summary>Decorates an actual shown notification without changing its message, queue or outcome.</summary>
public static class SakugaToastReaction
{
    public static void Shown(Control toast)
    {
        var app=Application.Current;
        if(app?.Resources["SakugaEnabled"] is not true || app.Resources["SakugaMotion"] as string != "Full" ||
            BMachine.UI.Services.SakugaMotionPolicy.IsReduced(app.Resources["SakugaReducedMotion"] is true) || !toast.IsEffectivelyVisible) return;
        var layer=Avalonia.Controls.Primitives.AdornerLayer.GetAdornerLayer(toast);
        if(layer is null)return;
        var host=layer.Children.OfType<SakugaFxHost>().FirstOrDefault();
        if(host is null){host=new SakugaFxHost { Width=layer.Bounds.Width,Height=layer.Bounds.Height };layer.Children.Add(host);}
        if(toast.TranslatePoint(new Point(toast.Bounds.Width/2,toast.Bounds.Height/2),host) is { } point)
            host.TriggerWord(point,false,"zuza");
    }
}
