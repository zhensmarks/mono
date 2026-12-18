using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;

namespace BMachine.UI.Views;

/// <summary>
/// Moves a live subtree, not a second processing view/model. The original host owns
/// handlers and resources; closing either window releases the floating root.
/// </summary>
public sealed class FloatingPanelHost : IDisposable
{
    private readonly Panel _home;
    private readonly Control _content;
    private readonly string _title;
    private readonly IResourceDictionary _resources;
    private readonly Action<bool> _setFloating;
    private readonly Action _restoreSelection;
    private readonly double _minWidth;
    private readonly double _minHeight;
    private readonly double _initialWidth;
    private readonly double _initialHeight;
    private Window? _owner;
    private int _index;
    private bool _disposed;
    private bool _pendingRestore;
    private PixelPoint? _position;
    private Size? _size;
    public PanelFloatingWindow? Window { get; private set; }

    public FloatingPanelHost(Panel home, Control content, string title,
        Action<bool> setFloating, Action restoreSelection, Avalonia.Controls.IResourceDictionary? resources = null,
        double minWidth = 0, double minHeight = 0, double initialWidth = 0, double initialHeight = 0)
    {
        _home = home;
        _content = content;
        _title = title;
        _resources = resources ?? home.Resources;
        _setFloating = setFloating;
        _restoreSelection = restoreSelection;
        _minWidth = minWidth;
        _minHeight = minHeight;
        _initialWidth = initialWidth;
        _initialHeight = initialHeight;
    }

    public void Detach(Window owner, object? dataContext)
    {
        if (_disposed) return;
        if (Window is { } existing)
        {
            if (existing.WindowState == WindowState.Minimized) existing.WindowState = WindowState.Normal;
            existing.Activate();
            return;
        }
        _owner = owner;
        owner.Closed += OnOwnerClosed;
        _index = _home.Children.IndexOf(_content);
        _home.Children.Remove(_content);
        // Explicit context survives the gap between parents; resources remain the
        // same instances from the declaring view, including #Root command bindings.
        _content.DataContext = dataContext;
        var window = new PanelFloatingWindow { DataContext = dataContext };
        Window = window;
        if (_minWidth > 0) window.MinWidth = _minWidth;
        if (_minHeight > 0) window.MinHeight = _minHeight;
        if (_initialWidth > 0) window.Width = _initialWidth;
        if (_initialHeight > 0) window.Height = _initialHeight;
        foreach (var resource in _resources) window.Resources[resource.Key] = resource.Value;
        if (_size is { } size) { window.Width = size.Width; window.Height = size.Height; }
        if (_position is { } position) { window.WindowStartupLocation = WindowStartupLocation.Manual; window.Position = position; }
        window.SetPanel(_title, _content);
        window.Closed += OnClosed;
        _setFloating(true);
        try { window.Show(); }
        catch { window.ReleasePanel(); Restore(); throw; }
    }

    public void Dock() => Window?.Close();

    private void OnClosed(object? sender, EventArgs e)
    {
        if (Window is not { } window) return;
        if (window.WindowState == WindowState.Normal)
        {
            _position = window.Position;
            _size = new Size(Math.Max(window.MinWidth, window.Bounds.Width), Math.Max(window.MinHeight, window.Bounds.Height));
        }
        window.ReleasePanel();
        window.DataContext = null;
        window.Resources.Clear();
        window.Closed -= OnClosed;
        Restore();
    }

    private void Restore()
    {
        Window = null;
        if (_owner != null) _owner.Closed -= OnOwnerClosed;
        _owner = null;
        _setFloating(false);
        if (!_disposed) _restoreSelection();
        if (_home.Children.Contains(_content))
        {
            _content.ClearValue(StyledElement.DataContextProperty);
            return;
        }
        // Navigation can remove the whole dashboard subtree from the visual tree
        // while a floating panel stays open. Re-inserting into an unrooted host is
        // safe once the host is attached again; defer until then instead of
        // throwing "Visual is attached to visual tree but root could not be found".
        if (_home.GetVisualRoot() != null)
        {
            InsertRestoredContent();
        }
        else
        {
            _pendingRestore = true;
            _home.AttachedToVisualTree -= OnHomeAttachedForRestore;
            _home.AttachedToVisualTree += OnHomeAttachedForRestore;
        }
    }

    private void OnHomeAttachedForRestore(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (!_pendingRestore) return;
        _pendingRestore = false;
        _home.AttachedToVisualTree -= OnHomeAttachedForRestore;
        if (!_home.Children.Contains(_content)) InsertRestoredContent();
    }

    private void InsertRestoredContent()
    {
        try
        {
            if (!_home.Children.Contains(_content))
                _home.Children.Insert(Math.Max(0, Math.Min(_index, _home.Children.Count)), _content);
        }
        catch (Avalonia.AvaloniaInternalException)
        {
            // Host root is mid-teardown; retry when it is attached again.
            _pendingRestore = true;
            _home.AttachedToVisualTree -= OnHomeAttachedForRestore;
            _home.AttachedToVisualTree += OnHomeAttachedForRestore;
            return;
        }
        _content.ClearValue(StyledElement.DataContextProperty);
    }

    private void OnOwnerClosed(object? sender, EventArgs e) => Dispose();

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _pendingRestore = false;
        _home.AttachedToVisualTree -= OnHomeAttachedForRestore;
        Dock();
        if (_owner != null) _owner.Closed -= OnOwnerClosed;
        _owner = null;
    }
}
