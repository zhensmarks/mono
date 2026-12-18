using System;
using BMachine.Core.Diagnostics;

namespace BMachine.UI.Services;

/// <summary>Guard the existing process logger, then attempt the independent durable channel once.</summary>
public static class FailureLog
{
    public static void TryWrite(IProcessLogService? logService, string level, string component, string operation, Exception exception)
    {
        try
        {
            logService?.AddLog($"[{level}] {component}.{operation}: {exception.GetType().Name}");
        }
        catch
        {
            // Do not recurse into a failing process logger or access its collection/dispatcher.
        }
        FailureDiagnostics.TryWrite(level, component, operation, exception);
    }
}
