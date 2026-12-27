using System;
using System.Threading;
using Avalonia.Threading;

namespace BMachine.UI.Services;

/// <summary>
/// Pembaca antrean agent di proses utama. Timer ringan 350 ms hanya membaca folder
/// <c>agent-queue</c>; jika kosong pekerjaan nol, dan perintah diterapkan ke UI lewat Dispatcher.
/// </summary>
public sealed class AgentBridgeHost : IDisposable
{
    public static AgentBridgeHost Current { get; } = new();

    private Timer? _timer;
    private string? _appDataDir;
    private int _draining;

    private AgentBridgeHost() { }

    public void Start(string appDataDir)
    {
        if (string.IsNullOrWhiteSpace(appDataDir)) return;
        _appDataDir = appDataDir;
        _timer ??= new Timer(_ => Drain(), null, TimeSpan.FromMilliseconds(350), TimeSpan.FromMilliseconds(350));
        Drain();
    }

    public void Drain()
    {
        if (_appDataDir is null) return;
        if (Interlocked.Exchange(ref _draining, 1) == 1) return;
        try
        {
            foreach (var command in AgentBridge.Drain(_appDataDir))
            {
                var captured = command;
                if (Dispatcher.UIThread.CheckAccess()) Apply(captured);
                else Dispatcher.UIThread.Post(() => Apply(captured));
            }
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            // Antrean bersifat best-effort; file yang terkunci akan dicoba lagi pada tick berikutnya.
        }
        finally
        {
            Interlocked.Exchange(ref _draining, 0);
        }
    }

    public static void Apply(AgentCommand command)
    {
        var island = DynamicIslandService.Current;
        switch (command.Kind)
        {
            case AgentCommandKind.SetActivity:
                island.SetAgentActivity(command.Title ?? "", command.Detail, command.Progress);
                break;
            case AgentCommandKind.ClearActivity:
                island.ClearAgentActivity();
                if (!string.IsNullOrWhiteSpace(command.Message))
                    island.ShowAgentToast("AI Agent", command.Message);
                break;
            case AgentCommandKind.Toast:
                island.ShowAgentToast(command.Title ?? "AI Agent", command.Body ?? "");
                break;
            case AgentCommandKind.SendNote:
                island.SendAgentNote(command.Text ?? "", command.Title);
                break;
        }
    }

    public void Dispose()
    {
        _timer?.Dispose();
        _timer = null;
    }
}
