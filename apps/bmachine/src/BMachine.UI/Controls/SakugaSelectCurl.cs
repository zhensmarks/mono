using System.Diagnostics;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.VisualTree;
using BMachine.UI.Services;

namespace BMachine.UI.Controls;

/// <summary>
/// Restrained adaptation of Cape-Whip's header spin-arc (accordion.js lines 62-65).
/// Decorative only: no popup delay, inline expansion, input interception or idle timer.
/// </summary>
public sealed class SakugaSelectCurl : Control
{
    private static readonly ConditionalWeakTable<ComboBox, SakugaSelectCurl> Installed = new();
    private static readonly Geometry Arc = Geometry.Parse("M22 10 A21 21 0 1 1 13 43 M8 36 L16 52 L24 38");
    private readonly Stopwatch _clock = new();
    private ComboBox? _owner;
    private AdornerLayer? _layer;
    public bool IsScheduled { get; private set; }
    public double Progress { get; private set; }
    public SakugaSelectCurl() { IsHitTestVisible = false; Focusable = false; ClipToBounds = false; }
    public static readonly AttachedProperty<bool> EnabledProperty =
        AvaloniaProperty.RegisterAttached<SakugaSelectCurl, ComboBox, bool>("Enabled");
    public static bool GetEnabled(ComboBox control) => control.GetValue(EnabledProperty);
    public static void SetEnabled(ComboBox control, bool value) => control.SetValue(EnabledProperty, value);
    static SakugaSelectCurl()
    {
        EnabledProperty.Changed.AddClassHandler<ComboBox>((owner, _) =>
        {
            owner.AttachedToVisualTree -= Attach;
            owner.DetachedFromVisualTree -= Detach;
            if (GetEnabled(owner))
            {
                owner.AttachedToVisualTree += Attach;
                owner.DetachedFromVisualTree += Detach;
                if (owner.GetVisualRoot() is not null) Install(owner);
            }
            else Remove(owner);
        });
    }
    private static void Attach(object? sender, VisualTreeAttachmentEventArgs e) { if (sender is ComboBox c) Install(c); }
    private static void Detach(object? sender, VisualTreeAttachmentEventArgs e) { if (sender is ComboBox c) Remove(c); }
    private static void Install(ComboBox owner)
    {
        if (Installed.TryGetValue(owner, out _) || AdornerLayer.GetAdornerLayer(owner) is not { } layer) return;
        var curl = new SakugaSelectCurl { _owner = owner, _layer = layer };
        AdornerLayer.SetAdornedElement(curl, owner);
        layer.Children.Add(curl);
        owner.PropertyChanged += curl.Changed;
        Installed.Add(owner, curl);
    }
    private static void Remove(ComboBox owner)
    {
        if (!Installed.TryGetValue(owner, out var curl)) return;
        owner.PropertyChanged -= curl.Changed;
        curl.Stop();
        curl._layer?.Children.Remove(curl);
        curl._owner = null; curl._layer = null;
        Installed.Remove(owner);
    }
    private bool MotionAllowed => _owner is { IsEffectivelyEnabled: true, IsEffectivelyVisible: true }
        && Application.Current?.Resources["SakugaEnabled"] is true
        && Application.Current.Resources["SakugaMotion"] is not "Off"
        && !SakugaMotionPolicy.IsReduced(Application.Current.Resources["SakugaReducedMotion"] is true);
    private void Changed(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != ComboBox.IsDropDownOpenProperty) return;
        if (_owner?.IsDropDownOpen != true || !MotionAllowed) { Stop(); return; }
        Progress = 0; _clock.Restart(); IsScheduled = true;
        SakugaScheduler.Add(Tick); InvalidateVisual();
    }
    private void Tick()
    {
        if (!MotionAllowed || _owner?.IsDropDownOpen != true || VisualRoot is null) { Stop(); return; }
        Progress = Math.Clamp(_clock.Elapsed.TotalSeconds / .18, 0, 1);
        if (Progress >= 1) Stop();
        else InvalidateVisual();
    }
    private void Stop()
    {
        IsScheduled = false; _clock.Stop(); SakugaScheduler.Remove(Tick); InvalidateVisual();
    }
    public override void Render(DrawingContext context)
    {
        if (!IsScheduled || !MotionAllowed || _owner is null) return;
        var glyph = _owner.GetVisualDescendants().OfType<PathIcon>().FirstOrDefault(p => p.Name == "DropDownGlyph");
        if (glyph is null || glyph.TranslatePoint(new Point(glyph.Bounds.Width / 2, glyph.Bounds.Height / 2), this) is not { } center) return;
        if (!_owner.TryFindResource("AccentColorBrush", out var brush) || brush is not IBrush accent) return;
        // Confined to the glyph's reserved end slot; never move the native face/label.
        using var opacity = context.PushOpacity(Math.Sin(Math.PI * Progress) * .85);
        using var transform = context.PushTransform(Matrix.CreateTranslation(-30, -30)
            * Matrix.CreateScale(.3, .3) * Matrix.CreateRotation(Progress * Math.PI * .6)
            * Matrix.CreateTranslation(center.X, center.Y));
        context.DrawGeometry(null, new Pen(accent, 4.4, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), Arc);
    }
}
