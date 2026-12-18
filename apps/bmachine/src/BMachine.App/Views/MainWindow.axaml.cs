using System;
using System.Collections.Generic;
using System.ComponentModel;
using CommunityToolkit.Mvvm.Messaging;
using BMachine.UI.Messages;
using Avalonia;
using Avalonia.Platform;
using Avalonia.Controls;
using Avalonia.Input;

namespace BMachine.App.Views;

public partial class MainWindow : Window
{
    private const double LogPanelWidth = 290;
    private bool _windowStateRestored;
    private readonly Dictionary<object, Control> _viewCache = new();
    private BMachine.App.ViewModels.MainWindowViewModel? _mainVm;
    private object? _shownVm;

    public MainWindow()
    {
        InitializeComponent();
        InitializeMessenger();
        DataContextChanged += OnWindowDataContextChanged;
    }

    private void OnWindowDataContextChanged(object? sender, EventArgs e)
    {
        if (_mainVm != null) _mainVm.PropertyChanged -= OnMainVmPropertyChanged;
        _mainVm = DataContext as BMachine.App.ViewModels.MainWindowViewModel;
        if (_mainVm != null)
        {
            _mainVm.PropertyChanged += OnMainVmPropertyChanged;
            ShowCurrentView(_mainVm.CurrentView);
        }
        else
        {
            _shownVm = null;
            ViewHost.Content = null;
        }
    }

    private void OnMainVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(BMachine.App.ViewModels.MainWindowViewModel.CurrentView))
            ShowCurrentView(_mainVm?.CurrentView);
    }

    // Keep one view instance per cached VM. Recreating DashboardView on every
    // Settings round-trip used to tear down attached floating windows and leave
    // duplicate workspaces behind.
    private void ShowCurrentView(object? vm)
    {
        if (vm == null)
        {
            _shownVm = null;
            ViewHost.Content = null;
            return;
        }
        if (ReferenceEquals(_shownVm, vm) && ReferenceEquals(ViewHost.Content, _viewCache.GetValueOrDefault(vm)))
            return;
        if (!_viewCache.TryGetValue(vm, out var view))
        {
            view = CreateView(vm);
            if (view == null) return;
            view.DataContext = vm;
            _viewCache[vm] = view;
        }
        _shownVm = vm;
        ViewHost.Content = view;
    }

    private static Control? CreateView(object vm) => vm switch
    {
        BMachine.UI.ViewModels.DashboardViewModel => new BMachine.UI.Views.DashboardView(),
        BMachine.UI.ViewModels.SettingsViewModel => new BMachine.UI.Views.SettingsView(),
        BMachine.UI.ViewModels.EditingCardListViewModel => new BMachine.UI.Views.EditingCardListView(),
        BMachine.UI.ViewModels.RevisionCardListViewModel => new BMachine.UI.Views.RevisionCardListView(),
        BMachine.UI.ViewModels.LateCardListViewModel => new BMachine.UI.Views.LateCardListView(),
        _ => null,
    };

    private void OnMinimizeClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximizeClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    private void OnCloseClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Close();

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control) && (e.Key == Key.E || e.Key == Key.N))
        {
            WeakReferenceMessenger.Default.Send(new RequestOpenExplorerWindowMessage());
            e.Handled = true;
        }
    }

    private void InitializeMessenger()
    {
        WeakReferenceMessenger.Default.Register<ToggleLogPanelMessage>(this, (r, m) =>
        {
            Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (m.Value)
                {
                    var screen = Screens.ScreenFromVisual(this);
                    if (screen != null)
                    {
                        var area = screen.WorkingArea;
                        var newWidth = Width + LogPanelWidth;
                        if (Position.X + newWidth > area.X + area.Width)
                            Position = new PixelPoint((int)Math.Max(area.X, Position.X - LogPanelWidth), Position.Y);
                    }
                    Width += LogPanelWidth;
                }
                else if (Width > LogPanelWidth)
                {
                    Width -= LogPanelWidth;
                }
            });
        });
    }

    protected override async void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        if (_windowStateRestored || DataContext is not BMachine.App.ViewModels.MainWindowViewModel vm) return;
        _windowStateRestored = true;

        var saved = await vm.GetSavedWindowState();
        if (saved.HasValue && saved.Value.W > MinWidth && saved.Value.H > MinHeight)
        {
            Width = saved.Value.W;
            Height = saved.Value.H;
            if (saved.Value.X != 0 || saved.Value.Y != 0)
                Position = new PixelPoint(saved.Value.X, saved.Value.Y);
            WindowState = saved.Value.State == WindowState.Maximized ? WindowState.Maximized : WindowState.Normal;
        }


        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            UpdateLayout();
            var root = this.FindControl<Control>("MainRoot");
            root?.InvalidateMeasure();
            root?.InvalidateArrange();
        }, Avalonia.Threading.DispatcherPriority.Background);
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (DataContext is not BMachine.App.ViewModels.MainWindowViewModel vm) return;

        var isLogPanelOpen = vm.CurrentLogPanelOpen;
        try
        {
            vm.SaveLogPanelStateAsync(isLogPanelOpen).GetAwaiter().GetResult();
            if (WindowState == WindowState.Normal)
            {
                var saveW = Bounds.Width > 0 ? Bounds.Width : Width;
                var saveH = Bounds.Height > 0 ? Bounds.Height : Height;
                vm.SaveWindowState(saveW, saveH, WindowState, Position.X, Position.Y, isLogPanelOpen)
                    .GetAwaiter().GetResult();
            }
        }
        catch (Exception ex)
        { BMachine.Core.Diagnostics.FailureDiagnostics.TryWrite("WARNING", "MainWindow", "OnClosing", ex);
            System.Diagnostics.Debug.WriteLine($"Error saving window state ({ex.GetType().Name}).");
        }
    }
}
