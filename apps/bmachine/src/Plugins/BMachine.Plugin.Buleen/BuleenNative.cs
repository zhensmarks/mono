using System.Runtime.InteropServices;

namespace BMachine.Plugin.Buleen;

/// <summary>
/// Jembatan ke island Buleen yang ditulis Rust (apps/bmachine-plugin-buleen).
///
/// Kontrak ABI (lihat src/lib.rs di crate Rust):
///   bmaslint_plugin_abi_version() -> u32           // harus 1
///   bmaslint_plugin_start(host: *const HostApi) -> i32  // 0 = sukses
///   bmaslint_plugin_stop() -> ()
///
/// HostApi: { u32 abi_version; const char* db_path; const char* plugins_dir; void (*log)(const char*); }
///
/// Library dimuat manual (NativeLibrary.Load) supaya plugin bisa dipasang di
/// beberapa lokasi berbeda tanpa menulis path absolut di DllImport.
/// </summary>
internal static class BuleenNative
{
    private const uint RequiredAbi = 1;

    [StructLayout(LayoutKind.Sequential)]
    private struct HostApi
    {
        public uint AbiVersion;
        public IntPtr DbPath;
        public IntPtr PluginsDir;
        public IntPtr Log;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void LogFn(IntPtr msg);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate uint AbiVersionFn();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int StartFn(ref HostApi host);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void StopFn();

    private static readonly object Gate = new();

    // Delegate log ditahan statis: kalau di-GC, callback dari thread Rust
    // menunjuk memori bebas dan proses crash.
    private static readonly LogFn LogSink = OnNativeLog;

    private static IntPtr _library;
    private static StartFn? _start;
    private static StopFn? _stop;
    private static Action<string>? _sink;

    public static bool IsLoaded => _library != IntPtr.Zero;
    public static bool IsRunning { get; private set; }
    public static string? LoadedFrom { get; private set; }
    public static string LastError { get; private set; } = string.Empty;

    /// <summary>Lokasi kandidat bulaen_plugin.dll, urut prioritas.</summary>
    public static IEnumerable<string> Candidates()
    {
        var baseDir = AppContext.BaseDirectory;
        yield return Path.Combine(baseDir, "extensions", "Buleen", "buleen_plugin.dll");
        yield return Path.Combine(baseDir, "Extensions", "Buleen", "buleen_plugin.dll");
        yield return Path.Combine(baseDir, "plugins", "Buleen", "buleen_plugin.dll");
        yield return Path.Combine(baseDir, "Plugins", "Buleen", "buleen_plugin.dll");
        yield return Path.Combine(baseDir, "buleen_plugin.dll");

        // Saat dijalankan dari bin/Debug|Release (dotnet run / build), DLL
        // Rust masih berada di crate-nya: 5 level di atas folder assembly.
        var probe = new DirectoryInfo(AppContext.BaseDirectory);
        for (var i = 0; i < 6 && probe != null; i++)
        {
            yield return Path.Combine(
                probe.FullName, "apps", "bmachine-plugin-buleen", "target", "release", "buleen_plugin.dll");
            probe = probe.Parent;
        }
    }

    public static string? ResolveLibraryPath()
        => Candidates().FirstOrDefault(p => !string.IsNullOrEmpty(p) && File.Exists(p));

    public static bool Start(string dbPath, string pluginsDir, Action<string> log)
    {
        lock (Gate)
        {
            if (IsRunning) return true;
            _sink = log;

            var path = ResolveLibraryPath();
            if (path == null)
            {
                LastError = "buleen_plugin.dll tidak ditemukan (dicari di extensions\\Buleen, plugins\\Buleen, base dir).";
                return false;
            }

            try
            {
                if (_library == IntPtr.Zero)
                {
                    _library = NativeLibrary.Load(path);
                    LoadedFrom = path;

                    var abiPtr = NativeLibrary.GetExport(_library, "bmaslint_plugin_abi_version");
                    var abi = Marshal.GetDelegateForFunctionPointer<AbiVersionFn>(abiPtr)();
                    if (abi != RequiredAbi)
                    {
                        LastError = $"ABI tidak cocok: host butuh {RequiredAbi}, DLL menyediakan {abi}.";
                        NativeLibrary.Free(_library);
                        _library = IntPtr.Zero;
                        return false;
                    }

                    _start = Marshal.GetDelegateForFunctionPointer<StartFn>(
                        NativeLibrary.GetExport(_library, "bmaslint_plugin_start"));
                    _stop = Marshal.GetDelegateForFunctionPointer<StopFn>(
                        NativeLibrary.GetExport(_library, "bmaslint_plugin_stop"));
                }
            }
            catch (Exception ex)
            {
                LastError = $"Gagal memuat native library: {ex.Message}";
                return false;
            }

            var dbPtr = Marshal.StringToHGlobalAnsi(dbPath);
            var dirPtr = Marshal.StringToHGlobalAnsi(pluginsDir);
            var logPtr = Marshal.GetFunctionPointerForDelegate(LogSink);
            try
            {
                var host = new HostApi
                {
                    AbiVersion = RequiredAbi,
                    DbPath = dbPtr,
                    PluginsDir = dirPtr,
                    Log = logPtr,
                };
                var rc = _start!(ref host);
                if (rc != 0)
                {
                    LastError = $"bmaslint_plugin_start mengembalikan kode {rc}.";
                    return false;
                }
                IsRunning = true;
                LastError = string.Empty;
                return true;
            }
            catch (Exception ex)
            {
                LastError = $"Panggilan start gagal: {ex.Message}";
                return false;
            }
            finally
            {
                Marshal.FreeHGlobal(dbPtr);
                Marshal.FreeHGlobal(dirPtr);
            }
        }
    }

    public static void Stop()
    {
        lock (Gate)
        {
            if (!IsRunning) return;
            try
            {
                _stop?.Invoke();
            }
            catch (Exception ex)
            {
                LastError = $"Panggilan stop gagal: {ex.Message}";
            }
            IsRunning = false;
        }
    }

    public static void Unload()
    {
        lock (Gate)
        {
            Stop();
            if (_library != IntPtr.Zero)
            {
                try { NativeLibrary.Free(_library); }
                catch { /* biarkan OS membersihkan saat proses keluar */ }
                _library = IntPtr.Zero;
                _start = null;
                _stop = null;
                LoadedFrom = null;
            }
        }
    }

    private static void OnNativeLog(IntPtr msg)
    {
        try
        {
            var text = msg == IntPtr.Zero ? string.Empty : Marshal.PtrToStringAnsi(msg) ?? string.Empty;
            _sink?.Invoke(text);
        }
        catch
        {
            // Log tidak boleh melempar ke thread Rust.
        }
    }
}
