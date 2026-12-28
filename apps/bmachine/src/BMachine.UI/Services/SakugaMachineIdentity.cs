using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace BMachine.UI.Services;
public static class SakugaMachineIdentity
{
    public static string Read()
    {
        if (!OperatingSystem.IsWindows())
        {
            try { return File.ReadAllText("/etc/machine-id").Trim(); } catch { return ""; }
        }
        try
        {
            using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var key = root.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
            if (key?.GetValue("MachineGuid") is string guid && !string.IsNullOrWhiteSpace(guid)) return guid.Trim();
        }
        catch { }
        try
        {
            if (GetVolumeInformation("C:\\", IntPtr.Zero, 0, out uint serial, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0) && serial != 0)
                return serial.ToString("X8");
        }
        catch { }
        return "";
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetVolumeInformationW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetVolumeInformation(string root, IntPtr name, uint size, out uint serial, IntPtr max, IntPtr flags, IntPtr fs, uint fsSize);
}
