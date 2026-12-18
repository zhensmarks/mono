using System;
using System.IO;
using BMachine.Core.Platform;

namespace BMachine.Core.Diagnostics;

/// <summary>Best-effort, type-only failure diagnostics on the existing Release log channel.</summary>
public static class FailureDiagnostics
{
    public static void TryWrite(string level, string component, string operation, Exception exception)
    {
        try
        {
            var record = $"[{level}] {component}.{operation}: {exception.GetType().Name}";
            try
            {
                var directory = Path.Combine(PlatformServiceFactory.Get().GetAppDataDirectory(), ".logs");
                Directory.CreateDirectory(directory);
                File.AppendAllText(Path.Combine(directory, "debug.log"), record + Environment.NewLine);
            }
            catch
            {
                // Terminal fallback: never send a sink failure back through a logger.
                try { Console.Error.WriteLine(record); }
                catch { }
            }
        }
        catch
        {
            // Formatting/exception metadata failure must not replace the original result.
        }
    }
}
