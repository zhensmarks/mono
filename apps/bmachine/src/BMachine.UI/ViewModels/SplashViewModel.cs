using System.Collections.ObjectModel;
using System.Reflection;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using BMachine.UI.Services;

namespace BMachine.UI.ViewModels;

public partial class SplashViewModel : ObservableObject
{
    [ObservableProperty] private string _statusText = LocalizationRuntime.Current?.GetString("startup.loading", "Loading…") ?? "Loading…";
    [ObservableProperty] private string _startupLabel = string.Empty;
    [ObservableProperty] private double _progress = 0;

    public string VersionText => (LocalizationRuntime.Current?.GetString("startup.versionLabel", "VERSION") ?? "VERSION") + " "
        + (Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "8.3.0");

    // For Terminal-style scrolling logs
    public ObservableCollection<string> TerminalLogs { get; } = new();

    public void AddLog(string message)
    {
        Dispatcher.UIThread.Post(() =>
        {
            TerminalLogs.Add($"> {message}");
            if (TerminalLogs.Count > 3) 
            {
                TerminalLogs.RemoveAt(0); // Keep only the latest 3 logs
            }
        });
    }
}
