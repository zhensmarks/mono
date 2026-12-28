using System.Runtime.InteropServices;

namespace BMachine.UI.Services;

/// <summary>Queries only on interaction/active frames: no idle polling or native event subscription.</summary>
public static class SakugaMotionPolicy
{
    public static bool IsReduced(bool explicitReduction, Func<bool?>? readAnimationsEnabled = null)
    {
        if (explicitReduction) return true;
        try { return (readAnimationsEnabled ?? ReadAnimationsEnabled)() is not true; }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        { return true; }
    }

    private static bool? ReadAnimationsEnabled()
    {
        if (!OperatingSystem.IsWindows()) return null;
        // SPI_GETCLIENTAREAANIMATION is the Windows accessibility animation setting.
        return SystemParametersInfo(0x1042, 0, out var enabled, 0) ? enabled != 0 : null;
    }

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(uint action, uint parameter, out int value, uint flags);
}
