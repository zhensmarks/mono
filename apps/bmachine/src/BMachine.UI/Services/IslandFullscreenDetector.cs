using System;
using System.Runtime.InteropServices;
using System.Text;

namespace BMachine.UI.Services;

/// <summary>
/// Deteksi aplikasi fullscreen di monitor yang sama dengan island (pola Luna Land):
/// hanya sembunyi untuk window foreground borderless yang menutupi seluruh monitor,
/// atau state D3D fullscreen/presentation Windows. Start menu, Alt+Tab, taskbar,
/// dan overlay shell lain tidak pernah memicu mode fullscreen.
/// </summary>
public static class IslandFullscreenDetector
{
    private const uint MonitorDefaultToNearest = 2;
    private const int GwlStyle = -16;
    private const int GwlExStyle = -20;
    private const uint WsCaption = 0x00C00000;
    private const uint WsThickFrame = 0x00040000;
    private const uint WsExToolWindow = 0x00000080;
    private const uint WsExTransparent = 0x00000020;
    private const uint WsExNoActivate = 0x08000000;
    private const int QunsRunningD3dFullScreen = 3;
    private const int QunsPresentationMode = 4;

    public static bool IsShellOverlayClass(string? className)
    {
        if (string.IsNullOrEmpty(className)) return false;
        return className is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd"
            or "XamlExplorerHostIslandWindow" or "MultitaskingViewFrame" or "TaskSwitcherWnd"
            or "TaskSwitcherOverlayWnd" or "ForegroundStaging" or "Windows.UI.Core.CoreWindow"
            or "Windows.UI.Input.InputSite.WindowClass" or "Shell_InputSwitchTopLevelWindow"
            or "TopLevelWindowForOverflowXamlIsland" or "Xaml_WindowedPopupClass" or "NotifyIconOverflowWindow"
            or "Shell_Dim" or "LivePreview" or "EdgeUiInputTopWndClass" or "LockScreenBackstopFrame"
            or "DummyDWMListenerWindow" or "ControlCenterWindow" or "PopupHost" or "ThumbnailDeviceHelperWnd";
    }

    public static bool IsFullscreenAppActive(IntPtr selfHwnd)
    {
        if (!OperatingSystem.IsWindows() || selfHwnd == IntPtr.Zero) return false;
        var foreground = GetForegroundWindow();
        if (foreground == IntPtr.Zero || foreground == selfHwnd || !IsWindowVisible(foreground)) return false;

        GetWindowThreadProcessId(foreground, out var processId);
        if (processId == Environment.ProcessId) return false;

        var className = new StringBuilder(128);
        if (GetClassNameW(foreground, className, className.Capacity) > 0 && IsShellOverlayClass(className.ToString()))
            return false;

        var foregroundMonitor = MonitorFromWindow(foreground, MonitorDefaultToNearest);
        var selfMonitor = MonitorFromWindow(selfHwnd, MonitorDefaultToNearest);
        if (foregroundMonitor == IntPtr.Zero || selfMonitor == IntPtr.Zero || foregroundMonitor != selfMonitor)
            return false;

        var info = new MonitorInfo { CbSize = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfoW(foregroundMonitor, ref info)) return false;
        var monitor = info.RcMonitor;

        if (SHQueryUserNotificationState(out var state) == 0 &&
            (state == QunsRunningD3dFullScreen || state == QunsPresentationMode))
            return true;

        if (IsZoomed(foreground)) return false;
        var style = GetWindowLongW(foreground, GwlStyle) & 0xFFFFFFFFL;
        if ((style & WsCaption) != 0 || (style & WsThickFrame) != 0) return false;
        var exStyle = GetWindowLongW(foreground, GwlExStyle) & 0xFFFFFFFFL;
        if ((exStyle & (WsExToolWindow | WsExTransparent | WsExNoActivate)) != 0) return false;

        if (!GetWindowRect(foreground, out var windowRect)) return false;
        return windowRect.Left <= monitor.Left && windowRect.Top <= monitor.Top &&
               windowRect.Right >= monitor.Right && windowRect.Bottom >= monitor.Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int CbSize;
        public Rect RcMonitor;
        public Rect RcWork;
        public uint DwFlags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassNameW(IntPtr hWnd, StringBuilder className, int maxCount);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hWnd, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfoW(IntPtr hMonitor, ref MonitorInfo info);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsZoomed(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern int GetWindowLongW(IntPtr hWnd, int index);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hWnd, out Rect rect);

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out int state);
}
