using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BMachine.UI.Models;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.RegressionTests;

/// <summary>
/// Regression for the NRE at RadialMenuWindow.OnPointerMoved when RadialSurface
/// was used without being resolved (window loads via AvaloniaXamlLoader.Load,
/// so there is no generated named field). Drives real pointer move/release
/// events through a headless window instead of only reading source text.
/// </summary>
public class RadialMenuWindowPointerTests
{
    private static RadialMenuWindow ShowWindow(RadialMenuViewModel vm, out RadialMenuItem north)
    {
        var window = new RadialMenuWindow
        {
            DataContext = vm,
            Width = 320,
            Height = 320
        };
        window.Show();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();

        // Opened fires vm.ResetPage() and rebuilds VisibleItems, so install the
        // probe item after Show.
        vm.VisibleItems.Clear();
        vm.SubmenuItems.Clear();
        north = new RadialMenuItem
        {
            FullName = "NORTH", ShortName = "N", TabId = "", Angle = 0,
            WedgeStartAngle = 337.5, WedgeSweepAngle = 45
        };
        vm.VisibleItems.Add(north);
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    [AvaloniaFact]
    public void PointerMoveAndRelease_RealWindow_UsesSurfaceWithoutThrowing()
    {
        var vm = new RadialMenuViewModel(null);
        var window = ShowWindow(vm, out var north);
        try
        {
            var surface = window.FindControl<Grid>("RadialSurface");
            Assert.NotNull(surface);
            Assert.Same(surface, window.GetVisualDescendants().OfType<Grid>().Single(g => g.Name == "RadialSurface"));
            Assert.True(surface!.Bounds.Width > 0 && surface.Bounds.Height > 0,
                $"surface bounds={surface.Bounds}");

            // Move over the north wedge (center 160,160; item radius 72).
            var move = new Point(160, 88);
            int moves = 0, releases = 0;
            Point? seen = null;
            window.PointerMoved += (_, e) =>
            {
                moves++;
                seen = e.GetPosition(surface);
            };
            window.PointerReleased += (_, _) => releases++;
            window.MouseMove(move);
            Dispatcher.UIThread.RunJobs();

            Assert.True(moves > 0, $"PointerMoved not delivered; moves={moves}");
            Assert.Same(north, vm.HighlightedItem);
            Assert.True(north.IsHighlighted);

            // Release in the deadzone center: handler must run against Surface too.
            var center = new Point(160, 160);
            window.MouseUp(center, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();

            Assert.True(releases > 0, $"PointerReleased not delivered; releases={releases}");
            Assert.Null(vm.HighlightedItem);
            Assert.False(north.IsHighlighted);

            // And an explicit translate through the cached Surface path.
            var translated = window.ToSurfacePoint(move);
            Assert.Equal(move, translated);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void PointerReleaseOutsideDeadzone_KeepsHitTestingOnSurface()
    {
        var vm = new RadialMenuViewModel(null);
        var window = ShowWindow(vm, out var north);
        try
        {
            // Click the north wedge directly: should highlight it, not throw.
            window.MouseDown(new Point(160, 88), MouseButton.Left);
            window.MouseUp(new Point(160, 88), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();

            Assert.Same(north, vm.HighlightedItem);
        }
        finally
        {
            window.Close();
        }
    }
}
