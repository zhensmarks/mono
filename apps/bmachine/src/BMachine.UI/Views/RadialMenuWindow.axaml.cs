using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using BMachine.UI.Models;
using BMachine.UI.ViewModels;

namespace BMachine.UI.Views;

public partial class RadialMenuWindow : Window
{
    private Control? _radialSurface;
    private RadialMenuItem? _pressedOuterItem;

    private Control Surface => _radialSurface ??=
        this.FindControl<Grid>("RadialSurface") ?? (Control)this;

    public RadialMenuWindow()
    {
        InitializeComponent();
        this.Deactivated += (s, e) => this.Hide(); // Auto-hide on focus loss
        
        // Track mouse movement for highlight
        this.PointerMoved += OnPointerMoved;
        this.PointerPressed += OnPointerPressed;
        this.PointerReleased += OnPointerReleased;
        this.PointerExited += (_, _) =>
        {
            _pressedOuterItem = null;
            (DataContext as RadialMenuViewModel)?.PointerLeftWheel();
        };
        
        // Reset page when window becomes visible
        this.Opened += (s, e) =>
        {
            if (DataContext is RadialMenuViewModel vm)
            {
                vm.ResetPage();
            }
        };
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (DataContext is RadialMenuViewModel vm)
        {
            var pos = e.GetPosition(Surface);
            vm.UpdateHighlight(pos, Surface.Bounds.Size);
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsVisibleProperty || change.Property == DataContextProperty)
        {
            _pressedOuterItem = null;
            if (change.Property == DataContextProperty && change.OldValue is RadialMenuViewModel previous)
                previous.IsVisible = false;
            if (DataContext is RadialMenuViewModel vm) vm.IsVisible = IsVisible;
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        Hide();
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        _pressedOuterItem = null;
        if (DataContext is not RadialMenuViewModel vm || e.GetCurrentPoint(Surface).Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed)
            return;
        vm.UpdateHighlight(e.GetPosition(Surface), Surface.Bounds.Size);
        if (vm.HighlightedItem is { } item && vm.SubmenuItems.Contains(item))
            _pressedOuterItem = item;
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        var pressedItem = _pressedOuterItem;
        _pressedOuterItem = null;
        if (DataContext is not RadialMenuViewModel vm) return;

        vm.UpdateReleaseHighlight(e.GetPosition(Surface), Surface.Bounds.Size);
        // Outer wedges and their labels aren't controls; only a left click on
        // the same petal takes this path. Inner buttons still own their clicks.
        if (e.InitialPressMouseButton == MouseButton.Left && pressedItem != null
            && ReferenceEquals(pressedItem, vm.HighlightedItem))
        {
            e.Handled = true;
            vm.ExecuteHighlighted();
        }
    }

    public void UpdateScreenPointer(PixelPoint screenPoint, bool isRelease)
    {
        if (!IsVisible || DataContext is not RadialMenuViewModel vm) return;
        var pos = ToSurfacePoint(this.PointToClient(screenPoint));
        if (isRelease)
        {
            vm.UpdateReleaseHighlight(pos, Surface.Bounds.Size);
            vm.ExecuteHighlighted();
        }
        else
        {
            vm.UpdateHighlight(pos, Surface.Bounds.Size);
        }
    }

    public Point ToSurfacePoint(Point windowPoint) =>
        this.TranslatePoint(windowPoint, Surface) ?? windowPoint;

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }
}
