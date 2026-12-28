using BMachine.UI.Services;

namespace BMachine.UI.ViewModels;

internal static class SpreadsheetSaveStatus
{
    public static string GetCompletionMessage(int savedCount)
    {
        var runtime = LocalizationRuntime.Current;
        return savedCount > 0
            ? runtime?.Format("spreadsheetmsg.saveAccepted", savedCount) ?? $"Save request accepted for {savedCount} cells."
            : runtime?.GetString("spreadsheetmsg.nothingToSave", "No changes to save.") ?? "No changes to save.";
    }
}
