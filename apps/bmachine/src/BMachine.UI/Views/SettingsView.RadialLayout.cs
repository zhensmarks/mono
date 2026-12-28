using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BMachine.UI.Services;
using BMachine.UI.ViewModels;

namespace BMachine.UI.Views;

public partial class SettingsView
{
    private const double RadialDragThreshold = 8;
    private IPointer? _radialPointer;
    private SettingsViewModel? _radialGestureVm;
    private Button? _radialPressedButton;
    private Point _radialPressPoint;
    private int _radialClickCount;
    private bool _radialDragging;
    private RadialSlotViewModel? _radialDragSource;
    private RadialOuterEditorSlot? _radialOuterSource;
    private (int Page, int Index)? _radialPreviewKey;
    private DispatcherTimer? _radialPageTimer;
    private bool _radialNavArmed;

    private void OnRadialRootPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_radialPointer != null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed ||
            DataContext is not SettingsViewModel vm || e.Source is not Visual source) return;

        var button = source.GetSelfAndVisualAncestors().OfType<Button>().FirstOrDefault();
        if (button?.Tag is RadialSlotViewModel slot && RadialSlotsControl.IsEffectivelyVisible &&
            (slot.Script != null || !string.IsNullOrEmpty(slot.NavigationLabel)))
        {
            // The displayed slot is mutable while previewing; keep the original script identity.
            _radialDragSource = new RadialSlotViewModel { Script = slot.Script, IsNavigationReserved = slot.IsNavigationReserved,
                NavigationLabel = slot.NavigationLabel, AbsoluteIndex = slot.AbsoluteIndex, PageIndex = slot.PageIndex };
        }
        else if (button?.Tag is RadialOuterEditorSlot outer && RadialOuterSlotsControl.IsEffectivelyVisible)
            _radialOuterSource = outer;
        else return;

        _radialGestureVm = vm;
        _radialPointer = e.Pointer;
        _radialPressedButton = button;
        _radialPressPoint = e.GetPosition(this);
        _radialClickCount = e.ClickCount;
        _radialNavArmed = true;
        RadialEditorArtboard.Focus();
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    private void OnRadialRootPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!ReferenceEquals(_radialPointer, e.Pointer) || _radialGestureVm is not { } vm) return;
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) { FinishRadialGesture(false); return; }
        if (!_radialDragging)
        {
            if (_radialDragSource?.IsNavigationReserved == true ||
                Within(e.GetPosition(this), _radialPressPoint, RadialDragThreshold)) return;
            if (_radialOuterSource is { } outer)
                _radialDragging = vm.BeginRadialOuterPreview(outer.Id);
            else if (_radialDragSource != null)
            {
                _radialDragging = true;
                vm.BeginRadialPreview();
                RadialDragGhostText.Text = _radialDragSource.Script?.DisplayCode ?? "";
            }
        }
        if (_radialDragging) UpdateRadialDrag(e, vm);
        e.Handled = true;
    }

    private void OnRadialRootPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton != MouseButton.Left || !ReferenceEquals(_radialPointer, e.Pointer) ||
            _radialGestureVm is not { } vm) return;

        if (_radialDragging)
        {
            UpdateRadialDrag(e, vm);
            FinishRadialGesture(true);
        }
        else
        {
            var clicked = _radialDragSource;
            var inside = _radialPressedButton is { } button && new Rect(button.Bounds.Size).Contains(e.GetPosition(button));
            var clickCount = _radialClickCount;
            FinishRadialGesture(false);
            if (inside && clicked != null)
            {
                if (clicked.IsNavigationReserved) SwitchRadialPage(vm);
                else
                {
                    vm.SelectRadialSubmenu(clicked.Script?.OriginalName);
                    if (clickCount == 2 && vm.RadialSlots.FirstOrDefault(x => x.AbsoluteIndex == clicked.AbsoluteIndex) is { } slot)
                        vm.SelectRadialSlotCommand.Execute(slot);
                }
            }
        }
        e.Handled = true;
    }

    private void OnRadialPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        if (ReferenceEquals(_radialPointer, e.Pointer)) FinishRadialGesture(false);
    }

    private void UpdateRadialDrag(PointerEventArgs e, SettingsViewModel vm)
    {
        if (_radialOuterSource != null)
        {
            var posOuter = e.GetPosition(RadialEditorArtboard);
            var slots = vm.RadialOuterSlots;
            var centers = slots.Select(x => (x.X + x.Size / 2, x.Y + x.Size / 2)).ToList();
            // The unoccupied portion of the outer ring is intentionally not a drop target.
            var nearest = RadialSlotPicker.FindNearest(centers, posOuter.X, posOuter.Y, 30);
            vm.PreviewRadialOuterSwap(nearest >= 0 ? nearest : null);
            return;
        }
        if (_radialDragSource == null) return;

        var pos = e.GetPosition(RadialSlotsControl);
        bool inside = Within(pos, new Point(100, 100), 104);
        RadialDragGhost.IsVisible = inside;
        Canvas.SetLeft(RadialDragGhost, pos.X - RadialSlotPicker.ButtonHalf);
        Canvas.SetTop(RadialDragGhost, pos.Y - RadialSlotPicker.ButtonHalf);

        var nav = vm.RadialSlots.FirstOrDefault(s => s.IsNavigationReserved && !string.IsNullOrEmpty(s.NavigationLabel));
        bool onNav = inside && nav != null && Within(pos, SlotCenter(nav), 26);
        UpdateRadialNavHover(vm, onNav);

        RadialSlotViewModel? target = null;
        if (inside && !onNav)
        {
            // Explicit empty pills are targets, but in the gaps only a populated pill has the broad hit radius.
            target = vm.RadialSlots.FirstOrDefault(s => s.IsEmpty && Within(pos, SlotCenter(s), 18));
            var occupied = vm.RadialSlots.Where(s => !s.IsNavigationReserved && s.Script != null).ToList();
            var hit = RadialSlotPicker.FindNearestForSlots(occupied.Select(s => (s.X, s.Y)).ToList(), pos.X, pos.Y);
            if (target == null && hit >= 0) target = occupied[hit];
        }

        var key = target == null ? ((int, int)?)null : (target.PageIndex, target.AbsoluteIndex);
        if (key != _radialPreviewKey)
        {
            _radialPreviewKey = key;
            vm.PreviewRadialSwap(_radialDragSource, target);
        }
        RadialDropHighlight.IsVisible = target != null;
        if (target != null)
        {
            var center = SlotCenter(target);
            Canvas.SetLeft(RadialDropHighlight, center.X - 22);
            Canvas.SetTop(RadialDropHighlight, center.Y - 22);
        }
    }

    private static bool Within(Point a, Point b, double radius)
    {
        var delta = a - b;
        return delta.X * delta.X + delta.Y * delta.Y < radius * radius;
    }

    private static Point SlotCenter(RadialSlotViewModel slot) => new(slot.X + RadialSlotPicker.ButtonHalf, slot.Y + RadialSlotPicker.ButtonHalf);

    private void UpdateRadialNavHover(SettingsViewModel vm, bool onNav)
    {
        if (!onNav)
        {
            _radialNavArmed = true;
            StopRadialPageTimer();
            return;
        }
        if (!_radialNavArmed || _radialPageTimer != null) return;
        _radialPageTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        _radialPageTimer.Tick += (_, _) =>
        {
            StopRadialPageTimer();
            _radialNavArmed = false;
            SwitchRadialPage(vm);
        };
        _radialPageTimer.Start();
    }

    private static void SwitchRadialPage(SettingsViewModel vm)
    {
        if (vm.RadialEditorPage == 0) vm.SwitchToRadialPage2Command.Execute(null);
        else vm.SwitchToRadialPage1Command.Execute(null);
    }

    private void FinishRadialGesture(bool drop)
    {
        if (_radialPointer is not { } pointer) return;
        var vm = _radialGestureVm;
        var outer = _radialOuterSource != null;
        var dragging = _radialDragging;
        var validInner = _radialPreviewKey is { } key && _radialDragSource is { } inner &&
            (key.Page != inner.PageIndex || key.Index != inner.AbsoluteIndex);
        _radialPointer = null;
        _radialGestureVm = null;
        _radialPressedButton = null;
        _radialDragSource = null;
        _radialOuterSource = null;
        _radialPreviewKey = null;
        _radialDragging = false;
        StopRadialPageTimer();
        RadialDragGhost.IsVisible = false;
        RadialDropHighlight.IsVisible = false;
        if (pointer.Captured == this) pointer.Capture(null);
        if (!dragging || vm == null) return;
        if (outer)
        {
            if (drop) vm.CommitRadialOuterPreview();
            else vm.CancelRadialOuterPreview();
        }
        else if (drop && validInner) vm.CommitRadialPreview();
        else vm.CancelRadialPreview();
    }

    private void StopRadialPageTimer()
    {
        _radialPageTimer?.Stop();
        _radialPageTimer = null;
    }
}
