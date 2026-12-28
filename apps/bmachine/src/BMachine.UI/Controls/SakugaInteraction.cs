using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace BMachine.UI.Controls;
/// <summary>Opt-in from global native styles; never swaps templates, commands or input semantics.</summary>
public sealed class SakugaInteraction : AvaloniaObject
{
    public static readonly AttachedProperty<bool> EnabledProperty = AvaloniaProperty.RegisterAttached<SakugaInteraction, Control, bool>("Enabled");
    public static bool GetEnabled(Control control) => control.GetValue(EnabledProperty);
    public static void SetEnabled(Control control, bool value) => control.SetValue(EnabledProperty, value);
    static SakugaInteraction()
    {
        EnabledProperty.Changed.AddClassHandler<Control>((control, change) =>
        {
            if (GetEnabled(control)) control.AddHandler(Button.ClickEvent, OnClick, RoutingStrategies.Bubble, true);
            else control.RemoveHandler(Button.ClickEvent, OnClick);
        });
    }
    private static void OnClick(object? sender, RoutedEventArgs args)
    {
        if (sender is not Button button || Application.Current?.Resources["SakugaEnabled"] is not true || button.Classes.Contains("StatBtn") || button.Classes.Contains("statWindowBtn")) return;
        bool important = button.Classes.Contains("primary") || button.Classes.Contains("Primary") || button.Classes.Contains("Action");
        var mode = Application.Current?.Resources["SakugaMotion"] as string ?? "Lite";
        if (mode == "Off" || (mode != "Full" && !important) || BMachine.UI.Services.SakugaMotionPolicy.IsReduced(Application.Current?.Resources["SakugaReducedMotion"] is true)) return;
        var layer = AdornerLayer.GetAdornerLayer(button);
        if (layer is null) return;
        var host = layer.Children.OfType<SakugaFxHost>().FirstOrDefault();
        if (host is null)
        {
            host = new SakugaFxHost { HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Stretch };
            AdornerLayer.SetAdornedElement(host, TopLevel.GetTopLevel(button)!);
            layer.Children.Add(host);
        }
        var point = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), host);
        // Class-based selection never inspects command payloads or claims async business success.
        string word = button.Classes.Contains("sakugaCopy") ? "kachi"
            : button.Classes.Contains("TrelloBoardTab") || button.Classes.Contains("tabHeader") ? "shun"
            : important ? "don" : "pon";
        if (point is { } p) host.TriggerWord(p, important, word);
    }
}
