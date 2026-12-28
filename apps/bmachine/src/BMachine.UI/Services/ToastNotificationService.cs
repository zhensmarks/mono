using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia.Threading;
using BMachine.SDK;
using BMachine.UI.Views.Controls;

namespace BMachine.UI.Services;

/// <summary>
/// In-app toast notification service dengan queue support.
/// Singleton pattern untuk akses global dari ViewModel.
/// </summary>
public class ToastNotificationService : INotificationService
{
    private const int PendingLimit = 32;
    private readonly object _gate = new();
    private readonly Queue<(string Message, ToastType Type)> _incoming = new();
    private bool _posted;
    private InAppToast? _toastControl;


    public static ToastNotificationService Instance { get; } = new();

    private ToastNotificationService() { }

    /// <summary>
    /// Register InAppToast control dari DashboardView.
    /// Dipanggil saat view loaded.
    /// </summary>
    public void RegisterToastControl(InAppToast toast)
    {
        Dispatcher.UIThread.VerifyAccess();
        lock (_gate)
        {
            if (ReferenceEquals(_toastControl, toast)) return;
            _incoming.Clear();
            _toastControl = toast;
        }
    }

    internal void UnregisterToastControl(InAppToast toast)
    {
        lock (_gate)
        {
            if (_toastControl != toast) return;
            _toastControl = null;
            _incoming.Clear();
        }
    }

    public void ShowInfo(string message, string? title = null)
    {
        EnqueueToast(message, ToastType.Info);
    }

    public void ShowSuccess(string message, string? title = null)
    {
        EnqueueToast(message, ToastType.Success);
    }

    public void ShowWarning(string message, string? title = null)
    {
        EnqueueToast(message, ToastType.Warning);
    }

    public void ShowError(string message, string? title = null)
    {
        EnqueueToast(message, ToastType.Error);
    }

    /// <summary>
    /// Real modal confirmation (was a stub that always returned true, which made confirmations
    /// meaningless — dangerous for irreversible actions such as a permanent delete).
    /// Fail-safe: if no window can host the dialog we return FALSE, so the caller does nothing.
    /// </summary>
    public async Task<bool> ShowConfirmAsync(string message, string? title = null)
    {
        try
        {
            if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
                return await ShowConfirmCoreAsync(message, title);

            var task = Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(
                () => ShowConfirmCoreAsync(message, title));
            return await task;
        }
        catch (System.Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Confirm] failed: {ex.Message}");
            return false;
        }
    }

    private static async Task<bool> ShowConfirmCoreAsync(string message, string? title)
    {
        var dialog = new Views.Dialogs.MantraData.MantraConfirmDialog(title ?? "Konfirmasi", message);

        var owner = ResolveOwnerWindow();
        if (owner == null)
        {
            System.Diagnostics.Debug.WriteLine("[Confirm] no owner window - refusing to guess an answer");
            return false;
        }

        return await dialog.ShowDialog<bool>(owner);
    }

    private static Avalonia.Controls.Window? ResolveOwnerWindow()
    {
        if (Avalonia.Application.Current?.ApplicationLifetime is
            Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
        {
            return desktop.Windows.FirstOrDefault(w => w.IsActive && w.IsVisible)
                ?? desktop.Windows.FirstOrDefault(w => w.IsVisible)
                ?? desktop.MainWindow;
        }

        return null;
    }

    private void EnqueueToast(string message, ToastType type)
    {
        lock (_gate)
        {
            if (_toastControl == null) return;
            if (_incoming.Count == PendingLimit) _incoming.Dequeue();
            _incoming.Enqueue((message, type));
            if (_posted) return;
            _posted = true;
        }
        Dispatcher.UIThread.Post(Drain);
    }

    private void Drain()
    {
        (string Message, ToastType Type)[] batch;
        lock (_gate)
        {
            batch = _incoming.ToArray();
            _incoming.Clear();
            _posted = false;
        }
        foreach (var item in batch) _toastControl?.Receive(item.Message, item.Type);
    }
}
