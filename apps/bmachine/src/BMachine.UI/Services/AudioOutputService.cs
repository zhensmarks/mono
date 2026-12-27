using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace BMachine.UI.Services;

public sealed record AudioOutputDevice(string Id, string Name, bool IsDefault);

/// <summary>
/// Pemilih output audio Windows (port win_audio.rs Luna Land): enumerasi endpoint render
/// lewat Core Audio COM, nama dari registry MMDevices, dan ganti default lewat PolicyConfig
/// (eConsole/eMultimedia/eCommunications sekaligus).
/// </summary>
public static class AudioOutputService
{
    private const int ERender = 0;
    private const int EConsole = 0;
    private const int EMultimedia = 1;
    private const int ECommunications = 2;
    private const int DeviceStateActive = 1;
    private const string RenderKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render\";

    public static IReadOnlyList<AudioOutputDevice> List()
    {
        if (!OperatingSystem.IsWindows()) return Array.Empty<AudioOutputDevice>();
        var result = new List<AudioOutputDevice>();
        IMMDeviceEnumerator? enumerator = null;
        IMMDeviceCollection? collection = null;
        IMMDevice? defaultDevice = null;
        try
        {
            enumerator = CreateEnumerator();
            var defaultId = "";
            if (enumerator.GetDefaultAudioEndpoint(ERender, EConsole, out defaultDevice) == 0 && defaultDevice is not null)
            {
                if (defaultDevice.GetId(out var id) == 0) defaultId = id ?? "";
            }
            if (enumerator.EnumAudioEndpoints(ERender, DeviceStateActive, out collection) != 0 || collection is null)
                return result;
            if (collection.GetCount(out var count) != 0) return result;
            var max = (int)Math.Min(count, 32);
            for (var i = 0; i < max; i++)
            {
                if (collection.Item((uint)i, out var device) != 0 || device is null) continue;
                try
                {
                    if (device.GetId(out var id) != 0 || string.IsNullOrWhiteSpace(id)) continue;
                    var name = FriendlyName(id) ?? "Audio Output";
                    result.Add(new AudioOutputDevice(id, CleanDisplayName(name), string.Equals(id, defaultId, StringComparison.OrdinalIgnoreCase)));
                }
                finally { Release(device); }
            }
            result.Sort((a, b) =>
            {
                var c = b.IsDefault.CompareTo(a.IsDefault);
                return c != 0 ? c : string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
            });
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or UnauthorizedAccessException or IOException)
        {
            // Audio service bisa sedang restart; UI cukup menampilkan daftar kosong.
        }
        finally
        {
            Release(defaultDevice);
            Release(collection);
            Release(enumerator);
        }
        return result;
    }

    public static AudioOutputDevice? CurrentDefault() => List().FirstOrDefault(device => device.IsDefault);

    /// <summary>Ganti default output; mengembalikan nama device baru atau null jika gagal.</summary>
    public static string? SetDefault(string deviceId)
    {
        if (!OperatingSystem.IsWindows() || string.IsNullOrWhiteSpace(deviceId)) return null;
        object? policyObject = null;
        try
        {
            policyObject = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9"))!);
            if (policyObject is not IPolicyConfig policy) return null;
            var ok = policy.SetDefaultEndpoint(deviceId, EConsole) == 0;
            policy.SetDefaultEndpoint(deviceId, EMultimedia);
            policy.SetDefaultEndpoint(deviceId, ECommunications);
            if (!ok) return null;
            return List().FirstOrDefault(device => device.IsDefault)?.Name;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or UnauthorizedAccessException)
        {
            return null;
        }
        finally { Release(policyObject); }
    }

    /// <summary>Pilih device berikutnya dalam daftar (default → berikutnya → kembali).</summary>
    public static string? Cycle()
    {
        var devices = List();
        if (devices.Count < 2) return devices.FirstOrDefault()?.Name;
        var current = 0;
        for (var i = 0; i < devices.Count; i++) { if (devices[i].IsDefault) { current = i; break; } }
        var next = devices[(current + 1) % devices.Count];
        return SetDefault(next.Id);
    }

    public static string CleanDisplayName(string? raw)
    {
        var text = (raw ?? "").Trim();
        if (text.Length == 0) return "Audio Output";
        var open = text.IndexOf('(');
        var close = text.LastIndexOf(')');
        if (open > 0 && close > open + 1)
        {
            var prefix = text[..open].Trim().ToLowerInvariant();
            if (prefix is "headphones" or "headset" or "speakers" or "earphones" or "hands-free ag audio")
            {
                var inner = text[(open + 1)..close].Trim();
                inner = inner.Replace(" Stereo", "", StringComparison.OrdinalIgnoreCase)
                    .Replace(" Hands-Free AG Audio", "", StringComparison.OrdinalIgnoreCase)
                    .Replace(" Hands-Free", "", StringComparison.OrdinalIgnoreCase).Trim();
                if (inner.Length > 0) return inner;
            }
        }
        return text;
    }

    private static string? FriendlyName(string deviceId)
    {
        try
        {
            var open = deviceId.LastIndexOf('{');
            var close = deviceId.LastIndexOf('}');
            if (open < 0 || close <= open) return null;
            var guid = deviceId[open..(close + 1)];
            using var key = Registry.LocalMachine.OpenSubKey(RenderKey + guid + @"\Properties");
            if (key is null) return null;
            return (key.GetValue("{a45c254e-df1c-4efd-8020-67d146a850e0},14") as string)
                ?? (key.GetValue("{a45c254e-df1c-4efd-8020-67d146a850e0},2") as string)
                ?? (key.GetValue("{b3f8fa53-0004-438e-9003-51a46e139bfc},6") as string);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            return null;
        }
    }

    private static IMMDeviceEnumerator CreateEnumerator()
    {
        var type = Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"))
            ?? throw new InvalidCastException("MMDeviceEnumerator CLSID tidak tersedia.");
        return (IMMDeviceEnumerator)(Activator.CreateInstance(type) ?? throw new InvalidCastException("MMDeviceEnumerator gagal dibuat."));
    }

    private static void Release(object? comObject)
    {
        if (comObject is null) return;
        try { if (Marshal.IsComObject(comObject)) Marshal.FinalReleaseComObject(comObject); }
        catch { /* COM object may already be released by the runtime. */ }
    }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
        [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr notify);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr notify);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int Item(uint index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, uint clsCtx, IntPtr activationParams,
            [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        [PreserveSig] int OpenPropertyStore(uint stgmAccess, out IntPtr properties);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out uint state);
    }

    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat([MarshalAs(UnmanagedType.LPWStr)] string deviceName, out IntPtr format);
        [PreserveSig] int GetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string deviceName, int bDefault, out IntPtr format);
        [PreserveSig] int ResetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string deviceName);
        [PreserveSig] int SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string deviceName, IntPtr endpointFormat, IntPtr mixFormat);
        [PreserveSig] int GetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string deviceName, int bDefault, out long defaultPeriod, out long minimumPeriod);
        [PreserveSig] int SetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string deviceName, ref long period);
        [PreserveSig] int GetShareMode([MarshalAs(UnmanagedType.LPWStr)] string deviceName, out IntPtr mode);
        [PreserveSig] int SetShareMode([MarshalAs(UnmanagedType.LPWStr)] string deviceName, IntPtr mode);
        [PreserveSig] int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string deviceName, IntPtr key, IntPtr value);
        [PreserveSig] int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string deviceName, IntPtr key, IntPtr value);
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string deviceName, int role);
        [PreserveSig] int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string deviceName, int visible);
    }
}
