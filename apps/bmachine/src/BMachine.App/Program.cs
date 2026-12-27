using Avalonia;
using System;
using System.Threading.Tasks;
using Abeng.BugReporter;
using System.Reflection;

namespace BMachine.App;

class Program
{
    // Pemakai: jangan sentuh logic/tampilan; ini hanya melempar laporan ke ProjectBot.
    private static readonly BugReporter _bug = new BugReporter("BMachine.v2");

    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static void Main(string[] args)
    {
        // CLI/MCP agent bridge harus jalan tanpa Avalonia (tidak membuka GUI).
        try
        {
            var agentData = BMachine.Core.Platform.PlatformServiceFactory.Get().GetAppDataDirectory();
            if (BMachine.UI.Services.AgentBridgeCli.TryRun(args, agentData, out var agentExit))
            {
                Environment.ExitCode = agentExit;
                return;
            }
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or ArgumentException)
        {
            Console.Error.WriteLine("agent: " + ex.Message);
            Environment.ExitCode = 2;
            return;
        }

        var qaOptions = BMachine.UI.Services.QaStartupOptions.Parse(args,
            Environment.GetEnvironmentVariable("BMACHINE_APPDATA_ROOT"));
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
                catch { }
                // Kirim ke ProjectBot (crash -> inbox + notifikasi Telegram "Project & Bug").
                if (qaOptions.AllowExternalIntegrations) _bug.ReportCrash(ex, appVersion: ThisVersion(), context: "unhandled");
            }
            catch { }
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
                catch { }
                if (qaOptions.AllowExternalIntegrations) _bug.ReportCrash(ex, appVersion: ThisVersion(), context: "unobserved-task");
            }
            catch { }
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
            catch { }
            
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
            catch { }
            if (qaOptions.AllowExternalIntegrations) _bug.ReportCrash(ex, appVersion: ThisVersion(), context: "main-loop");
            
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
