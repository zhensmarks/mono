using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Notifications;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace BMachine.UI.Controls;

/// <summary>
/// Observes native popup state without handling input or owning a timer. Uses one
/// bounded reaction per accepted transition: select seam/clap, dialog landing/zip,
/// tooltip click and notification arrival/dismissal. Does not delay native UI to
/// reproduce the upstream web component's staged choreography or claim work succeeded.
/// </summary>
public sealed class SakugaPopupInteraction : AvaloniaObject
{
    public static readonly AttachedProperty<bool> EnabledProperty =
        AvaloniaProperty.RegisterAttached<SakugaPopupInteraction, Control, bool>("Enabled");
    private static readonly ConditionalWeakTable<Control, Subscription> Subscriptions = new();
    public static bool GetEnabled(Control control) => control.GetValue(EnabledProperty);
    public static void SetEnabled(Control control, bool value) => control.SetValue(EnabledProperty, value);
    static SakugaPopupInteraction()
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
        private Popup? _popup;
        private bool _popupOpened;
        public Subscription(Control control)
        {
            _control = control;
            control.AttachedToVisualTree += Attached;
            control.DetachedFromVisualTree += Detached;
            if (control is Popup or Window || control.GetVisualRoot() is not null) Listen();
        }
        private void Attached(object? sender, VisualTreeAttachmentEventArgs e) => Listen();
        private void Detached(object? sender, VisualTreeAttachmentEventArgs e)
        {
            if (_control is Window) return; // Closed follows visual detach; no input subscription.
            Unlisten();
            // Popup disposes its host (detaching the presenter) BEFORE raising Closed.
            // Retain only through this synchronous native close; no per-control timer.
            var popup = _popup;
            if (popup is null) return;
            Dispatcher.UIThread.Post(() =>
            {
                if (!_listening && ReferenceEquals(popup, _popup)) UnbindPopup();
            });
        }
        private void BindPopup(Popup popup)
        {
            if (ReferenceEquals(_popup, popup)) return;
            UnbindPopup();
            _popup = popup;
            popup.Opened += PopupOpened;
            popup.Closed += PopupClosed;
        }
        private void UnbindPopup()
        {
            if (_popup is { } popup)
            {
                popup.Opened -= PopupOpened;
                popup.Closed -= PopupClosed;
                _popup = null;
            }
            _popupOpened = false;
        }
        private bool OwnsPopupReaction(Control target) =>
            _control.IsEffectivelyVisible && _control.IsEffectivelyEnabled &&
            (_control is Popup || _popup is { } popup && !GetEnabled(popup)) &&
            !(target is ComboBox or MenuItem && GetEnabled(target)) &&
            !(_popup?.Child is ToolTip && GetEnabled(target));
        private void PopupOpened(object? sender, EventArgs e)
        {
            _popupOpened = true;
            if (_popup?.PlacementTarget is { } target && OwnsPopupReaction(target))
                React(target, _popup.Child switch { FlyoutPresenter => "zudon", ToolTip => "kachi", _ => "shupa" });
        }
        private void PopupClosed(object? sender, EventArgs e)
        {
            if (_popupOpened && _popup?.PlacementTarget is { } target && _popup.Child is not ToolTip && OwnsPopupReaction(target))
                React(target, _popup.Child is FlyoutPresenter ? "shu" : "pachin");
            _popupOpened = false;
        }
        private void Listen()
        {
            if (_listening) return;
            _listening = true;
            _control.PropertyChanged += Changed;
            _control.Loaded += Loaded;
            if (_control is Window window)
            {
                window.Opened += WindowOpened;
                window.Closed += WindowClosed;
            }
            if (_control is MenuItem item) item.Click += Clicked;
            if (_control is Popup popup) BindPopup(popup);
            else if (_control is FlyoutPresenter or ToolTip or ContextMenu or MenuFlyoutPresenter && _control.FindLogicalAncestorOfType<Popup>() is { } owner) BindPopup(owner);
            if (_control is ComboBox combo)
            {
                combo.DropDownOpened += Opened;
                combo.DropDownClosed += Closed;
            }
        }
        private void Unlisten()
        {
            if (!_listening) return;
            _listening = false;
            _control.PropertyChanged -= Changed;
            _control.Loaded -= Loaded;
            if (_control is Window window)
            {
                window.Opened -= WindowOpened;
                window.Closed -= WindowClosed;
            }
            if (_control is MenuItem item) item.Click -= Clicked;
            if (_control is ComboBox combo)
            {
                combo.DropDownOpened -= Opened;
                combo.DropDownClosed -= Closed;
            }
        }
        private void Opened(object? sender, EventArgs e) => React(_control, "shupa");
        private void Closed(object? sender, EventArgs e) => React(_control, "pachin");
        private Control? _dialogAnchor;
        private void WindowOpened(object? sender, EventArgs e)
        {
            if (_control is Window { Owner: Window owner })
            {
                _dialogAnchor = owner.Content as Control ?? owner.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => AdornerLayer.GetAdornerLayer(c) is not null);
                // The themed dialog face emits its landing on impact, inside the modal.
                if (_control is not Window { Content: Border face } || SakugaSurfaceArt.GetKind(face) != "Dialog")
                    if (_dialogAnchor is { } anchor) React(anchor, "zudon");
            }
        }
        private void WindowClosed(object? sender, EventArgs e)
        {
            if (_dialogAnchor is { } anchor) React(anchor, "shu");
            _dialogAnchor = null;
            Unlisten();
        }
        private void Loaded(object? sender, RoutedEventArgs e)
        {
            if (_control is NotificationCard { IsClosing: false, IsClosed: false }) React(_control, "zuza");
        }
        private void Clicked(object? sender, RoutedEventArgs e)
        {
            // A bubbling child click must not replay on its submenu parent.
            if (ReferenceEquals(e.Source, _control) && _control is MenuItem { HasSubMenu: false } && !_control.Classes.Contains("sakugaNativeCopy")) React(_control, "pachin");
        }
        private void Changed(object? sender, AvaloniaPropertyChangedEventArgs e)
        {
            if (Equals(e.OldValue, e.NewValue)) return;
            if (_control is ComboBox { SelectedIndex: >= 0 } && e.Property == SelectingItemsControl.SelectedIndexProperty)
                React(_control, "pachin");
            else if (_control is MenuItem && e.Property == MenuItem.IsSubMenuOpenProperty)
                React(_control, e.NewValue is true ? "shupa" : "pachin");
            else if (e.Property == ToolTip.IsOpenProperty && e.NewValue is true)
                React(_control, "kachi");
            else if (_control is NotificationCard && e.Property == NotificationCard.IsClosingProperty && e.NewValue is true)
                React(_control, "fuwa"); // dismissal puff, never a success assertion
        }
        public void Dispose()
        {
            Unlisten();
            UnbindPopup();
            _dialogAnchor = null;
            _control.AttachedToVisualTree -= Attached;
            _control.DetachedFromVisualTree -= Detached;
        }
    }

    internal static void React(Control control, string word)
    {
        var resources = Application.Current?.Resources;
        if (resources?["SakugaEnabled"] is not true || resources["SakugaMotion"] is not "Full" ||
            Services.SakugaMotionPolicy.IsReduced(resources["SakugaReducedMotion"] is true) ||
            !control.IsEffectivelyVisible || !control.IsEffectivelyEnabled || control.GetVisualRoot() is null ||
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
            host.TriggerWord(point, false, word, dialogExit: word == "shu");
    }
}
