using Avalonia;
using System;
using System.Threading.Tasks;
using Abeng.BugReporter;
using System.Reflection;

namespace BMachine.App;

class Program
{
    private static void WriteEmergencyDiagnostic(string operation, Exception exception)
    {
        var record = $"[WARNING] Program.{operation}.CrashChannel: {exception.GetType().Name}";
        try { Console.Error.WriteLine(record); }
        catch { }
        try
        {
            var directory = System.IO.Path.Combine(BMachine.Core.Platform.PlatformServiceFactory.Get().GetAppDataDirectory(), ".logs");
            System.IO.Directory.CreateDirectory(directory);
            System.IO.File.AppendAllText(System.IO.Path.Combine(directory, "debug.log"), record + Environment.NewLine);
        }
        catch { }
    }

    // Pemakai: jangan sentuh logic/tampilan; ini hanya melempar laporan ke ProjectBot.
    private static readonly BugReporter _bug = new BugReporter("BMachine.v2");

    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static void Main(string[] args)
    {
        // Removed: Reduce process priority to Normal (default) to ensure UI responsiveness 
        // when a heavy application like Photoshop is focused.

        // Global Exception Handler
        AppDomain.CurrentDomain.UnhandledException += (sender, e) =>
        {
            try
            {
                var ex = e.ExceptionObject as Exception
                    ?? new InvalidOperationException("An unhandled non-Exception object was reported.");
                // Try AppData path
                try 
                {
                    var appData = BMachine.Core.Platform.PlatformServiceFactory.Get().GetAppDataDirectory();
                    var logPath = System.IO.Path.Combine(appData, "crash_report.txt");
                    string crashMsg = $"[{DateTime.Now}] FATAL UNHANDLED EXCEPTION:\n{ex}\n\n";
                    System.IO.File.AppendAllText(logPath, crashMsg);
                }
                catch (Exception exception) { WriteEmergencyDiagnostic("UnhandledExceptionWriteCrashReport", exception); }
                // Kirim ke ProjectBot (crash -> inbox + notifikasi Telegram "Project & Bug").
                _bug.ReportCrash(ex, appVersion: ThisVersion(), context: "unhandled");
            }
            catch (Exception exception) { WriteEmergencyDiagnostic("UnhandledExceptionHandler", exception); }
        };

        TaskScheduler.UnobservedTaskException += (sender, e) =>
        {
            try
            {
                var ex = e.Exception;
                try
                {
                    var appData = BMachine.Core.Platform.PlatformServiceFactory.Get().GetAppDataDirectory();
                    var logPath = System.IO.Path.Combine(appData, "crash_report.txt");
                    string crashMsg = $"[{DateTime.Now}] UNOBSERVED TASK EXCEPTION:\n{ex}\n\n";
                    System.IO.File.AppendAllText(logPath, crashMsg);
                }
                catch (Exception exception) { WriteEmergencyDiagnostic("UnobservedTaskWriteCrashReport", exception); }
                _bug.ReportCrash(ex, appVersion: ThisVersion(), context: "unobserved-task");
            }
            catch (Exception exception) { WriteEmergencyDiagnostic("UnobservedTaskHandler", exception); }
            e.SetObserved();
        };

        try
        {
            var appData = BMachine.Core.Platform.PlatformServiceFactory.Get().GetAppDataDirectory();
            string logFolder = System.IO.Path.Combine(appData, ".logs");
            string debugLog = System.IO.Path.Combine(logFolder, "debug.log");

            // Ensure .logs folder exists
            System.IO.Directory.CreateDirectory(logFolder);
            try
            {
                using (var fs = new System.IO.FileStream(debugLog, System.IO.FileMode.Create, System.IO.FileAccess.Write, System.IO.FileShare.ReadWrite))
                using (var sw = new System.IO.StreamWriter(fs))
                {
                    sw.WriteLine($"App Starting... [{DateTime.Now}]");
                }
#if DEBUG
                global::System.Diagnostics.Trace.Listeners.Add(new global::System.Diagnostics.TextWriterTraceListener(debugLog));
                global::System.Diagnostics.Trace.AutoFlush = true;
#endif
            }
            catch (Exception exception) { WriteEmergencyDiagnostic("DebugLogSetup", exception); }
            
            BuildAvaloniaApp()
                .StartWithClassicDesktopLifetime(args);
        }
        catch (Exception ex)
        {
            try
            {
                var appData = BMachine.Core.Platform.PlatformServiceFactory.Get().GetAppDataDirectory();
                var logPath = System.IO.Path.Combine(appData, "crash_report.txt");
                string crashMsg = $"[{DateTime.Now}] MAIN LOOP CRASH:\n{ex}\n\n";
                System.IO.File.AppendAllText(logPath, crashMsg);
            }
            catch (Exception exception) { WriteEmergencyDiagnostic("MainLoopCrashReport", exception); }
            _bug.ReportCrash(ex, appVersion: ThisVersion(), context: "main-loop");
            
            throw; // Re-throw to ensure process exit code is error
        }
    }

    // Baca <Version> dari csproj (AssemblyInformationalVersion) supaya laporan
    // tahu di versi mana bug terjadi. Fallback aman kalau kosong.
    private static string? ThisVersion()
    {
        try
        {
            var v = System.Reflection.Assembly.GetExecutingAssembly()
                .GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>()?
                .InformationalVersion;
            return string.IsNullOrWhiteSpace(v) ? null : v.Split('+')[0];
        }
        catch { return null; }
    }


    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
