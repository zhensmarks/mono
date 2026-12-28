using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using BMachine.UI.Services;
using BMachine.UI.ViewModels;

namespace BMachine.UI.Views;

/// <summary>Top-level floating pill. Motion ticks only while the island changes size.</summary>
public partial class DynamicIslandWindow : Window
{
    private static DynamicIslandWindow? _instance;
    private readonly DispatcherTimer _clockTimer = new() { Interval = TimeSpan.FromSeconds(15) };
    private readonly DispatcherTimer _layoutTimer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly DispatcherTimer _fullscreenTimer = new() { Interval = TimeSpan.FromMilliseconds(1000) };
    private readonly Stopwatch _layoutWatch = new();
    private DynamicIslandViewModel? _vm;
    private WindowLayout _layoutFrom;
    private WindowLayout _layoutTo;
    private bool _hiddenForFullscreen;

    private const double LayoutTransitionSeconds = 0.24;

    public static bool ShouldAnimateLayout(bool reducedMotion) => !reducedMotion;

    private readonly record struct WindowLayout(double Width, double Height, PixelPoint Position, double Opacity);

    public static DynamicIslandWindow? Instance => _instance;

    public DynamicIslandWindow()
    {
        InitializeComponent();
        _instance = this;
        Screens.Changed += OnScreensChanged;
        Closed += (_, _) =>
        {
            Screens.Changed -= OnScreensChanged;
            _clockTimer.Stop();
            _clockTimer.Tick -= OnClockTick;
            _layoutTimer.Stop();
            _layoutTimer.Tick -= OnLayoutTick;
            _fullscreenTimer.Stop();
            _fullscreenTimer.Tick -= OnFullscreenTick;
            if (ReferenceEquals(_instance, this)) _instance = null;
        };
        _clockTimer.Tick += OnClockTick;
        _layoutTimer.Tick += OnLayoutTick;
        _fullscreenTimer.Tick += OnFullscreenTick;
        try { Avalonia.Controls.Win32Properties.AddWndProcHookCallback(this, OnWin32WndProc); }
        catch (Exception) { /* non-Windows atau platform tanpa dukungan hook */ }
    }

    private const uint WmNcHitTest = 0x0084;

    [StructLayout(LayoutKind.Sequential)]
    private struct Win32Rect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out Win32Rect rect);

    /// <summary>
    /// Windows mengunci tinggi minimum window top-level (~39 px walau Height=4 DIP). Di mode
    /// garis, area di bawah garis 4 px harus click-through supaya klik di aplikasi lain tidak
    /// ikut membuka island — kembalikan HTTRANSPARENT untuk semua titik di luar garis.
    /// </summary>
    private IntPtr OnWin32WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != WmNcHitTest || _vm is not { IsLine: true }) return IntPtr.Zero;
        var lp = lParam.ToInt64();
        var sx = unchecked((short)(lp & 0xFFFF));
        var sy = unchecked((short)((lp >> 16) & 0xFFFF));
        if (!GetWindowRect(hWnd, out var rect)) return IntPtr.Zero;
        var scaling = RenderScaling <= 0 ? 1.0 : RenderScaling;
        var lineHeight = Math.Max(1, (int)Math.Ceiling(DynamicIslandMetrics.LineHeight * scaling));
        var relX = sx - rect.Left;
        var relY = sy - rect.Top;
        if (relX < 0 || relX >= rect.Right - rect.Left || relY < 0 || relY >= lineHeight)
        {
            handled = true;
            return (IntPtr)(-1); // HTTRANSPARENT
        }
        return IntPtr.Zero;
    }

    private void OnScreensChanged(object? sender, EventArgs e) => Dispatcher.UIThread.Post(() => { if (IsVisible) ApplyLayout(); });

    public void Bind(DynamicIslandViewModel vm)
    {
        _vm = vm;
        DataContext = vm;
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(DynamicIslandViewModel.IsExpanded))
                Dispatcher.UIThread.Post(AnimateLayout);
            else if (e.PropertyName == nameof(DynamicIslandViewModel.IsLine))
            {
                RefreshClock();
                Dispatcher.UIThread.Post(AnimateLayout);
            }
            else if (e.PropertyName == nameof(DynamicIslandViewModel.Track) && _vm.IsPill
                     && (Math.Abs(_layoutTo.Width - _vm.SurfaceWidth) >= 0.5 || Math.Abs(_layoutTo.Height - _vm.SurfaceHeight) >= 0.5))
                Dispatcher.UIThread.Post(AnimateLayout);
            else if (e.PropertyName == nameof(DynamicIslandViewModel.IsPointerInside) && _vm.IsPill
                     && (Math.Abs(_layoutTo.Width - _vm.SurfaceWidth) >= 0.5 || Math.Abs(_layoutTo.Height - _vm.SurfaceHeight) >= 0.5))
                Dispatcher.UIThread.Post(AnimateLayout);
            else if (e.PropertyName is nameof(DynamicIslandViewModel.SurfaceWidth) or nameof(DynamicIslandViewModel.SurfaceHeight)
                     && _vm.IsPill && (Math.Abs(_layoutTo.Width - _vm.SurfaceWidth) >= 0.5 || Math.Abs(_layoutTo.Height - _vm.SurfaceHeight) >= 0.5))
                Dispatcher.UIThread.Post(AnimateLayout);
            else if (e.PropertyName is nameof(DynamicIslandViewModel.Size)
                or nameof(DynamicIslandViewModel.Position)
                or nameof(DynamicIslandViewModel.Opacity)
                or nameof(DynamicIslandViewModel.IsEnabled))
                Dispatcher.UIThread.Post(ApplyLayout);
            else if (e.PropertyName == nameof(DynamicIslandViewModel.FullscreenAutoHide))
                Dispatcher.UIThread.Post(CheckFullscreenState);
        };
        vm.UpdateClock(DateTime.Now);
        ApplyLayout();
    }

    private void RefreshClock()
    {
        _clockTimer.Stop();
        if (!IsVisible || _vm is not { IsEnabled: true, IsLine: false } vm) return;
        var now = DateTime.Now;
        vm.UpdateClock(now);
        _clockTimer.Interval = TimeSpan.FromMilliseconds(60_000 - now.Second * 1_000 - now.Millisecond);
        _clockTimer.Start();
    }

    private void StopClock()
    {
        if (_clockTimer.IsEnabled) _clockTimer.Stop();
    }

    public void Resume()
    {
        if (_vm is null || !_vm.IsEnabled) return;
        ApplyLayout();
        RefreshClock();
        if (!_fullscreenTimer.IsEnabled) _fullscreenTimer.Start();
        CheckFullscreenState();
    }

    public void Suspend()
    {
        StopClock();
        _fullscreenTimer.Stop();
        _layoutTimer.Stop();
        _layoutWatch.Stop();
    }

    private void OnClockTick(object? sender, EventArgs e) => RefreshClock();

    private void OnFullscreenTick(object? sender, EventArgs e) => CheckFullscreenState();

    /// <summary>
    /// Sembunyikan pill saat aplikasi fullscreen aktif di monitor yang sama; tampilkan lagi
    /// setelah keluar. Window tetap bisa dipulihkan ketika setelan FullscreenAutoHide dimatikan.
    /// </summary>
    private void CheckFullscreenState()
    {
        if (_vm is null) return;
        var hwnd = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (_hiddenForFullscreen)
        {
            var stillFullscreen = _vm.IsEnabled && _vm.FullscreenAutoHide
                && IslandFullscreenDetector.IsFullscreenAppActive(hwnd);
            if (!stillFullscreen) RestoreFromFullscreen();
            return;
        }
        if (!IsVisible || !_vm.IsEnabled || !_vm.FullscreenAutoHide) return;
        if (!IslandFullscreenDetector.IsFullscreenAppActive(hwnd)) return;
        _hiddenForFullscreen = true;
        Hide();
    }

    private void RestoreFromFullscreen()
    {
        _hiddenForFullscreen = false;
        if (_vm is not { IsEnabled: true } || IsVisible) return;
        ShowActivated = false;
        Show();
        ShowActivated = true;
        ApplyLayout();
        RefreshClock();
    }

    private void OnLayoutTick(object? sender, EventArgs e)
    {
        var progress = Math.Clamp(_layoutWatch.Elapsed.TotalSeconds / LayoutTransitionSeconds, 0, 1);
        // Smooth ease-out with a restrained spring tail: quick response, no overshoot/jitter.
        var eased = 1 - Math.Pow(1 - progress, 3.2);
        ApplyInterpolatedLayout(eased);
        if (progress >= 1)
        {
            _layoutTimer.Stop();
            _layoutWatch.Stop();
            ApplyInterpolatedLayout(1);
        }
    }

    private static double Lerp(double from, double to, double progress) => from + (to - from) * progress;

    private static int Lerp(int from, int to, double progress) => (int)Math.Round(Lerp((double)from, to, progress));

    private void ApplyInterpolatedLayout(double progress)
    {
        Width = Lerp(_layoutFrom.Width, _layoutTo.Width, progress);
        Height = Lerp(_layoutFrom.Height, _layoutTo.Height, progress);
        Position = new PixelPoint(
            Lerp(_layoutFrom.Position.X, _layoutTo.Position.X, progress),
            Lerp(_layoutFrom.Position.Y, _layoutTo.Position.Y, progress));
        Opacity = Lerp(_layoutFrom.Opacity, _layoutTo.Opacity, progress);
    }

    private void AnimateLayout()
    {
        var reducedMotion = Application.Current?.Resources["SakugaReducedMotion"] is true;
        if (_vm is null || !_vm.IsEnabled || !IsVisible || !ShouldAnimateLayout(reducedMotion))
        {
            ApplyLayout();
            return;
        }

        _layoutFrom = new WindowLayout(Width, Height, Position, Opacity);
        _layoutTo = CalculateLayout();
        if (Math.Abs(_layoutFrom.Width - _layoutTo.Width) < 0.5
            && Math.Abs(_layoutFrom.Height - _layoutTo.Height) < 0.5)
        {
            ApplyLayout();
            return;
        }
        _layoutWatch.Restart();
        if (!_layoutTimer.IsEnabled) _layoutTimer.Start();
    }

    private WindowLayout CalculateLayout()
    {
        if (_vm is null) return new WindowLayout(Width, Height, Position, Opacity);
        var width = _vm.SurfaceWidth;
        var height = _vm.SurfaceHeight;
        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen is null) return new WindowLayout(width, height, Position, _vm.Opacity);

        var scaling = screen.Scaling <= 0 ? 1.0 : screen.Scaling;
        var area = screen.WorkingArea;
        var (x, y) = DynamicIslandAppearance.Place(
            _vm.Position, width, height,
            area.X / scaling, area.Y / scaling, area.Width / scaling, area.Height / scaling, _vm.TopMargin,
            isLine: _vm.IsLine);
        var yPixel = _vm.IsLine && _vm.Position != DynamicIslandAppearance.BottomCenter
            ? area.Y : (int)Math.Round(y * scaling);
        return new WindowLayout(width, height,
            new PixelPoint((int)Math.Round(x * scaling), yPixel), _vm.Opacity);
    }

    /// <summary>Set target size/position immediately; used on first show and settings changes.</summary>
    public void ApplyLayout()
    {
        if (_vm is null) return;
        if (!_vm.IsEnabled)
        {
            _hiddenForFullscreen = false;
            Hide();
            Suspend();
            return;
        }
        _layoutTimer.Stop();
        _layoutWatch.Stop();
        _layoutTo = CalculateLayout();
        _layoutFrom = _layoutTo;
        ApplyInterpolatedLayout(1);
    }
}
