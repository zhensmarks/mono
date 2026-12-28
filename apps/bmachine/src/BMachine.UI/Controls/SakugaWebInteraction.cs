using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;

namespace BMachine.UI.Controls;

/// <summary>
/// Opt-in reaction adapter, not an input implementation. Observes accepted native state
/// changes; never replaces templates, edits values, executes commands or handles input.
/// The shared host/state owns rate limiting, capacity, lifetime and scheduling.
/// </summary>
public sealed class SakugaWebInteraction : AvaloniaObject
{
    public static readonly AttachedProperty<bool> EnabledProperty =
        AvaloniaProperty.RegisterAttached<SakugaWebInteraction, Control, bool>("Enabled");
    private static readonly ConditionalWeakTable<Control, Subscription> Subscriptions = new();
    public static bool GetEnabled(Control control) => control.GetValue(EnabledProperty);
    public static void SetEnabled(Control control, bool value) => control.SetValue(EnabledProperty, value);

    static SakugaWebInteraction()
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
            _control.PropertyChanged += Changed;
        }
        private void Unlisten()
        {
            if (!_listening) return;
            _listening = false;
            _control.PropertyChanged -= Changed;
        }
        public void Dispose()
        {
            Unlisten();
            _control.AttachedToVisualTree -= Attached;
            _control.DetachedFromVisualTree -= Detached;
        }
        private void Changed(object? sender, AvaloniaPropertyChangedEventArgs e)
        {
            if (Equals(e.OldValue, e.NewValue)) return;
            string? word = null;
            bool important = false;
            // Original checkbox/checkbox.js: check = zuza; uncheck = small puff.
            if (_control is CheckBox && e.Property == ToggleButton.IsCheckedProperty)
                word = e.NewValue is true ? "zuza" : "fuwa";
            // Original radio/radio.js only reacts on the newly selected option.
            else if (_control is RadioButton && !_control.Classes.Contains("TrelloBoardTab") && !_control.Classes.Contains("tabHeader") && e.Property == ToggleButton.IsCheckedProperty && e.NewValue is true)
                word = "pon";
            // input/input.js and tabs/tabs.js have dust/wedges, not lettering.
            // Use the host's soft-puff / wind vocabulary as the native approximation.
            // Text is never inspected or retained (including password fields).
            else if (_control is TextBox { IsFocused: true, IsReadOnly: false } && e.Property == TextBox.TextProperty)
                word = "fuwa";
            else if (_control is Slider && e.Property == RangeBase.ValueProperty)
                word = "shu";
            else if (_control is Expander && e.Property == Expander.IsExpandedProperty)
                word = e.NewValue is true ? "basa" : "pachin"; // accordion/accordion.js
            else if (_control is TabControl { SelectedIndex: >= 0 } && e.Property == SelectingItemsControl.SelectedIndexProperty && e.OldValue is int oldIndex && oldIndex >= 0)
                word = "shu";
            else if (_control is ProgressBar { IsIndeterminate: false } progress && e.Property == RangeBase.ValueProperty && e.OldValue is double oldValue)
            {
                // progress/progress.js: rumble in mid-load; don ONLY at actual 100%.
                // This is a progress milestone, not a claim that business work succeeded.
                if (progress.Maximum > progress.Minimum && oldValue < progress.Maximum && progress.Value >= progress.Maximum)
                { word = "don"; important = true; }
                else if (progress.Maximum > progress.Minimum && oldValue <= progress.Minimum + (progress.Maximum - progress.Minimum) * .3 && progress.Value > progress.Minimum + (progress.Maximum - progress.Minimum) * .3 && progress.Value < progress.Minimum + (progress.Maximum - progress.Minimum) * .9)
                    word = "gogo";
            }
            if (word is not null) React(_control, word, important);
        }
    }

    internal static void React(Control control, string word, bool important)
    {
        var resources = Application.Current?.Resources;
        if (resources?["SakugaEnabled"] is not true || !control.IsEffectivelyVisible || !control.IsEffectivelyEnabled || control.GetVisualRoot() is null) return;
        string mode = resources["SakugaMotion"] as string ?? "Lite";
        if (mode == "Off" || (mode != "Full" && !important) || Services.SakugaMotionPolicy.IsReduced(resources["SakugaReducedMotion"] is true) || TopLevel.GetTopLevel(control) is Window { WindowState: WindowState.Minimized }) return;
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
