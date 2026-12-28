// Painted source: Sakuga VFX by Justin Finkelman (2026), MIT; see Assets/Sakuga/web-toggle/LICENSE.txt.
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BMachine.UI.Services;

namespace BMachine.UI.Controls;

/// <summary>The original MIT painted toggle; native switch owns input, state and automation.</summary>
public sealed class SakugaToggleVisual : Control
{
    private Control? _track;
    private AdornerLayer? _layer;
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ToggleSwitch, SakugaToggleVisual> Installed = new();
    private IDisposable? _hiddenTrack;
    private readonly Stopwatch _clock = new();
    private ToggleSwitch? _toggle;
    private bool _on;
    public int Frame { get; private set; }
    public bool IsScheduled { get; private set; }
    public SakugaToggleVisual() { IsHitTestVisible = false; ClipToBounds = false; }

    internal static int SequenceFrame(bool on, double seconds) => on
        ? Math.Min(42, (int)(Math.Max(0, seconds) * 30))
        : Math.Max(0, 11 - (int)(Math.Max(0, seconds) * 30));

    internal void Bind(ToggleSwitch toggle)
    {
        _toggle = toggle;
        _on = toggle.IsChecked == true;
        Frame = _on ? 42 : 0;
        toggle.PropertyChanged += Changed;
        toggle.LayoutUpdated += UpdateTrack;
    }

    private void UpdateTrack(object? sender, EventArgs e)
    {
        var track = _toggle?.GetVisualDescendants().OfType<Control>()
            .FirstOrDefault(c => c.Name == "PART_SwitchKnob")?.GetVisualParent() as Control;
        if (_track != track) { _hiddenTrack?.Dispose(); _hiddenTrack = null; _track = track; }
        if (Application.Current?.Resources["SakugaEnabled"] is not true)
        { _hiddenTrack?.Dispose(); _hiddenTrack = null; return; }
        if (_track is not null)
            _hiddenTrack ??= _track.Bind(OpacityProperty, new Binding { Source = 0d, Priority = BindingPriority.Animation });
    }

    private static bool MotionAllowed => Application.Current?.Resources["SakugaEnabled"] is true
        && Application.Current.Resources["SakugaMotion"] is not "Off"
        && !SakugaMotionPolicy.IsReduced(Application.Current.Resources["SakugaReducedMotion"] is true);

    private void Changed(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != ToggleButton.IsCheckedProperty) return;
        _on = _toggle?.IsChecked == true;
        if (!MotionAllowed || VisualRoot is null || !IsEffectivelyVisible)
        { Finish(); return; }
        // Upstream ON=0..42, OFF=11..0. Rapid reversals restart the corresponding drawing.
        Frame = SequenceFrame(_on, 0);
        _clock.Restart();
        IsScheduled = true;
        SakugaScheduler.Add(Tick);
        InvalidateVisual();
    }

    private void Stop() { IsScheduled = false; _clock.Stop(); SakugaScheduler.Remove(Tick); }
    private void Finish() { Frame = _on ? 42 : 0; Stop(); InvalidateVisual(); }
    private void Tick()
    {
        if (!MotionAllowed || !IsEffectivelyVisible || VisualRoot is null
            || TopLevel.GetTopLevel(this) is Window { WindowState: WindowState.Minimized })
        { Finish(); return; }
        Frame = SequenceFrame(_on, _clock.Elapsed.TotalSeconds);
        InvalidateVisual();
        if (Frame == (_on ? 42 : 0)) Stop();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_toggle is not null) { _toggle.PropertyChanged -= Changed; _toggle.LayoutUpdated -= UpdateTrack; }
        _hiddenTrack?.Dispose(); _hiddenTrack = null; _track = null;
        Stop();
        base.OnDetachedFromVisualTree(e);
    }

    public override void Render(DrawingContext context)
    {
        if (_toggle is null || Application.Current?.Resources["SakugaEnabled"] is not true) return;
        if (_track is null || _track.Bounds.Width <= 0) return;
        var origin = _track.TranslatePoint(default, this) ?? default;
        var size = _track.Bounds.Size;
        DrawPaintedFrame(context, Frame, new Rect(origin, size), TopLevel.GetTopLevel(this)?.RenderScaling ?? 1);
    }

    internal static void DrawPaintedFrame(DrawingContext context, int frame, Rect track, double renderScaling)
    {
        double scale = track.Width / 108;
        // Register every drawing, including the resting frames, to the same upstream canvas.
        var dest = new Rect(track.Center.X - 75 * scale, track.Center.Y - 115.6 * scale, 150 * scale, 162.5 * scale);
        int pixels = Math.Clamp((int)Math.Ceiling(dest.Width * renderScaling), 1, 128);
        var (image, source) = PaintedFrames.Get(frame, pixels);
        context.DrawImage(image, source, dest);
    }

    /// <summary>One shared, bounded decode per atlas/endpoint, never per control or per frame.</summary>
    internal static class PaintedFrames
    {
        private static Bitmap? _atlas, _off, _on;
        internal static long DecodedBytes => Bytes(_atlas) + Bytes(_off) + Bytes(_on);
        private static long Bytes(Bitmap? b) => b is null ? 0 : (long)b.PixelSize.Width * b.PixelSize.Height * 4;
        private static Bitmap Load(ref Bitmap? slot, string file, int width)
        {
            if (slot is not null && slot.PixelSize.Width >= width) return slot;
            using var stream = AssetLoader.Open(new Uri("avares://BMachine.UI/Assets/Sakuga/web-toggle/" + file));
            var next = Bitmap.DecodeToWidth(stream, width, BitmapInterpolationMode.HighQuality);
            slot?.Dispose();
            return slot = next;
        }
        internal static (Bitmap image, Rect source) Get(int frame, int pixels)
        {
            pixels = Math.Clamp(pixels, 1, 128);
            if (frame is 0 or 42)
            {
                var endpoint = frame == 0 ? Load(ref _off, "00.png", pixels) : Load(ref _on, "42.png", pixels);
                return (endpoint, new Rect(endpoint.Size));
            }
            var atlas = Load(ref _atlas, "atlas.png", pixels * 8);
            double w = atlas.Size.Width / 8, h = atlas.Size.Height / 6;
            return (atlas, new Rect(frame % 8 * w, frame / 8 * h, w, h));
        }
    }

    public static readonly AttachedProperty<bool> EnabledProperty = AvaloniaProperty.RegisterAttached<SakugaToggleVisual, ToggleSwitch, bool>("Enabled");
    public static bool GetEnabled(ToggleSwitch target) => target.GetValue(EnabledProperty);
    public static void SetEnabled(ToggleSwitch target, bool value) => target.SetValue(EnabledProperty, value);
    static SakugaToggleVisual()
    {
        EnabledProperty.Changed.AddClassHandler<ToggleSwitch>((toggle, _) =>
        {
            toggle.AttachedToVisualTree -= Attach;
            toggle.DetachedFromVisualTree -= Detach;
            if (GetEnabled(toggle))
            {
                toggle.AttachedToVisualTree += Attach;
                toggle.DetachedFromVisualTree += Detach;
                Dispatcher.UIThread.Post(() => Install(toggle));
            }
            else Uninstall(toggle);
        });
    }
    private static void Attach(object? sender, VisualTreeAttachmentEventArgs e) { if (sender is ToggleSwitch t) Install(t); }
    private static void Detach(object? sender, VisualTreeAttachmentEventArgs e) { if (sender is ToggleSwitch t) Uninstall(t); }
    private static void Uninstall(ToggleSwitch toggle)
    {
        if (!Installed.TryGetValue(toggle, out var visual)) return;
        Installed.Remove(toggle);
        visual._layer?.Children.Remove(visual);
        visual._layer = null;
    }
    private static void Install(ToggleSwitch toggle)
    {
        if (!GetEnabled(toggle) || toggle.GetVisualRoot() is null) return;
        var layer = AdornerLayer.GetAdornerLayer(toggle);
        if (layer is null || Installed.TryGetValue(toggle, out _)) return;
        var visual = new SakugaToggleVisual { _layer = layer };
        visual.Bind(toggle);
        AdornerLayer.SetAdornedElement(visual, toggle);
        visual.SetValue(AdornerLayer.IsClipEnabledProperty, false);
        Installed.Add(toggle, visual);
        layer.Children.Add(visual);
    }
}
