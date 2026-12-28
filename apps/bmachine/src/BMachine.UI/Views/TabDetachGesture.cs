using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace BMachine.UI.Views;

internal static class TabDetachGesture
{
    public static void Attach(RadioButton tab, Action detach)
    {
        IPointer? active = null;
        Point start = default;
        tab.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
        {
            if (active != null || tab.Parent is not Panel strip ||
                e.GetCurrentPoint(tab).Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed) return;
            active = e.Pointer;
            start = e.GetPosition(strip);
            e.Pointer.Capture(tab);
        }, RoutingStrategies.Tunnel);
        tab.AddHandler(InputElement.PointerMovedEvent, (_, e) =>
        {
            if (active != e.Pointer || tab.Parent is not Panel strip) return;
            var position = e.GetPosition(strip);
            if (!e.GetCurrentPoint(tab).Properties.IsLeftButtonPressed) { active = null; return; }
            if (new Rect(strip.Bounds.Size).Contains(position) || ((Vector)(position - start)).Length < 8) return;
            active = null;
            e.Handled = true;
            e.Pointer.Capture(null);
            detach();
        }, RoutingStrategies.Tunnel, true);
        tab.AddHandler(InputElement.PointerReleasedEvent, (_, e) =>
        {
            if (active == e.Pointer) active = null;
        }, RoutingStrategies.Tunnel, true);
        tab.PointerCaptureLost += (_, e) => { if (active == e.Pointer) active = null; };
        tab.DetachedFromVisualTree += (_, _) => active = null;
        tab.KeyDown += (_, e) => { if (e.Key == Key.Escape) active = null; };
    }
}
