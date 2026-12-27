using System;
using Avalonia.Threading;

namespace BMachine.UI.Services;

/// <summary>
/// Coalesces rapid UI events (for example each keystroke in a live-filter box or
/// a two-way bound editor) into one callback after the input settles.
/// Create and schedule it from the UI thread. The timer is created lazily so
/// view-models constructed off the dispatcher do not allocate UI resources.
/// </summary>
public sealed class UiDebouncedAction : IDisposable
{
    private readonly Action _action;
    private readonly TimeSpan _interval;
    private DispatcherTimer? _timer;
    private bool _pending;
    private bool _disposed;

    public UiDebouncedAction(Action action, TimeSpan interval)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (interval <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(interval), "Debounce interval must be positive.");

        _action = action;
        _interval = interval;
    }

    public bool IsPending => _pending;

    /// <summary>Restarts the settle window; only the last scheduled callback runs.</summary>
    public void Schedule()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _pending = true;
        if (_timer is null)
        {
            _timer = new DispatcherTimer { Interval = _interval };
            _timer.Tick += OnTick;
        }
        else if (_timer.IsEnabled)
        {
            _timer.Stop();
        }
        _timer.Start();
    }

    /// <summary>Runs a pending callback immediately, cancelling the timer.</summary>
    public bool Flush()
    {
        if (_disposed || !_pending) return false;
        _pending = false;
        _timer?.Stop();
        _action();
        return true;
    }

    public void Cancel()
    {
        _pending = false;
        _timer?.Stop();
    }

    private void OnTick(object? sender, EventArgs e)
    {
        if (_disposed) return;
        _timer?.Stop();
        if (!_pending) return;
        _pending = false;
        _action();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _pending = false;
        if (_timer is not null)
        {
            _timer.Stop();
            _timer.Tick -= OnTick;
        }
    }
}
