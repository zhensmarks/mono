using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace BMachine.UI.Controls;

/// <summary>
/// Opt-in decoration of native drag/drop delivery, never an implementation of file handling.
/// Does not enable AllowDrop, inspect data, change effects/Handled, or signal processing success.
/// Source: dropzone/dropzone.js crater dropzone. The shared host approximates its 3D rocks,
/// shockwave, smoke and thrust wedges; native control geometry and content stay untouched.
/// </summary>
public sealed class SakugaDropInteraction : AvaloniaObject
{
    public static readonly AttachedProperty<bool> EnabledProperty =
        AvaloniaProperty.RegisterAttached<SakugaDropInteraction, Control, bool>("Enabled");
    private static readonly ConditionalWeakTable<Control, Subscription> Subscriptions = new();

    public static bool GetEnabled(Control control) => control.GetValue(EnabledProperty);
    public static void SetEnabled(Control control, bool value) => control.SetValue(EnabledProperty, value);

    static SakugaDropInteraction()
    {
        EnabledProperty.Changed.AddClassHandler<Control>((control, _) =>
        {
            if (GetEnabled(control)) Subscriptions.GetValue(control, c => new Subscription(c));
            else if (Subscriptions.TryGetValue(control, out var subscription))
            {
                subscription.Dispose();
                Subscriptions.Remove(control);
            }
        });
    }

    private sealed class Subscription : IDisposable
    {
        private readonly Control _control;
        private bool _listening;
        private int _dragDepth;

        public Subscription(Control control)
        {
            _control = control;
            control.AttachedToVisualTree += Attached;
            control.DetachedFromVisualTree += Detached;
            if (control.GetVisualRoot() is not null) Listen();
        }

        private void Attached(object? sender, VisualTreeAttachmentEventArgs e) => Listen();
        private void Detached(object? sender, VisualTreeAttachmentEventArgs e) => Unlisten();
        private void Listen()
        {
            if (_listening) return;
            _listening = true;
            // Observe even when an existing file handler has already handled the delivery.
            _control.AddHandler(DragDrop.DropEvent, Drop, RoutingStrategies.Bubble, handledEventsToo: true);
            _control.AddHandler(DragDrop.DragEnterEvent, Enter, RoutingStrategies.Bubble, handledEventsToo: true);
            _control.AddHandler(DragDrop.DragLeaveEvent, Leave, RoutingStrategies.Bubble, handledEventsToo: true);
        }
        private void Unlisten()
        {
            if (!_listening) return;
            _listening = false;
            _dragDepth = 0;
            _control.RemoveHandler(DragDrop.DropEvent, Drop);
            _control.RemoveHandler(DragDrop.DragEnterEvent, Enter);
            _control.RemoveHandler(DragDrop.DragLeaveEvent, Leave);
        }
        private void Enter(object? sender, DragEventArgs e)
        {
            // Source hover: side wobble, levitating pebbles and gogo on entry only.
            // No DragOver subscription, persistent transform or repeating hover scheduler.
            if (_dragDepth++ == 0) { SakugaSurfaceArt.Play(_control, "hover"); React(_control, "gogo", important: false); }
        }
        private void Leave(object? sender, DragEventArgs e) => _dragDepth = Math.Max(0, _dragDepth - 1);
        private void Drop(object? sender, DragEventArgs e)
        {
            _dragDepth = 0;
            // This is an impact on delivery, NOT the source demo's delayed 'done'/checkmark.
            SakugaSurfaceArt.Play(_control, "impact");
            React(_control, "dogon", important: true);
        }
        public void Dispose()
        {
            Unlisten();
            _control.AttachedToVisualTree -= Attached;
            _control.DetachedFromVisualTree -= Detached;
        }
    }

    private static void React(Control control, string word, bool important)
    {
        var resources = Application.Current?.Resources;
        if (resources?["SakugaEnabled"] is not true || !control.IsEffectivelyVisible ||
            !control.IsEffectivelyEnabled || control.GetVisualRoot() is null) return;
        string mode = resources["SakugaMotion"] as string ?? "Lite";
        if (mode == "Off" || (mode != "Full" && !important) ||
            Services.SakugaMotionPolicy.IsReduced(resources["SakugaReducedMotion"] is true) ||
            TopLevel.GetTopLevel(control) is Window { WindowState: WindowState.Minimized }) return;
        var layer = AdornerLayer.GetAdornerLayer(control);
        if (layer is null) return;
        var host = layer.Children.OfType<SakugaFxHost>().FirstOrDefault();
        if (host is null)
        {
            host = new SakugaFxHost
            {
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Stretch
            };
            AdornerLayer.SetAdornedElement(host, TopLevel.GetTopLevel(control)!);
            layer.Children.Add(host);
        }
        if (control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), host) is { } point)
            host.TriggerWord(point, important, word);
    }
}
