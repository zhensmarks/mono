using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using BMachine.UI.Controls;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class SakugaDropInteractionTests
{
    private static void Configure(bool enabled = true, string motion = "Full", bool reduced = false)
    {
        Application.Current!.Resources["SakugaEnabled"] = enabled;
        Application.Current.Resources["SakugaMotion"] = motion;
        Application.Current.Resources["SakugaReducedMotion"] = reduced;
    }

    private static SakugaFxHost? Host(Control control) =>
        AdornerLayer.GetAdornerLayer(control)?.Children.OfType<SakugaFxHost>().SingleOrDefault();

    private static DragEventArgs Deliver(Control control, RoutedEvent<DragEventArgs> routedEvent,
        DataTransfer data, bool handled = false)
    {
        var args = new DragEventArgs(routedEvent, data, control, new Point(50, 60), KeyModifiers.Control)
        {
            DragEffects = DragDropEffects.Copy,
            Handled = handled
        };
        control.RaiseEvent(args);
        return args;
    }

    private static void ClearHost(Control control)
    {
        if (Host(control) is { } host) AdornerLayer.GetAdornerLayer(control)!.Children.Remove(host);
    }

    [AvaloniaFact]
    public void DragHoverIsOneShotAndNestedEnterLeaveDoesNotRestartIt()
    {
        Configure();
        var zone = new Border();
        SakugaDropInteraction.SetEnabled(zone, true);
        var window = new Window { Width = 400, Height = 240, Content = zone };
        using var data = new DataTransfer();
        try
        {
            window.Show(); SettingsSidebarResizeTests.Flush(window);
            var enter = Deliver(zone, DragDrop.DragEnterEvent, data);
            Assert.False(enter.Handled);
            Assert.Equal(DragDropEffects.Copy, enter.DragEffects);
            Assert.Equal("gogo", Host(zone)?.LastWord);
            // Finite burst must expire while the drag is still hovering (no idle loop).
            var host = Host(zone)!;
            Thread.Sleep(520);
            host.TickForTest();
            Assert.False(host.IsScheduled);
            ClearHost(zone);
            Deliver(zone, DragDrop.DragOverEvent, data);
            Deliver(zone, DragDrop.DragEnterEvent, data); // nested child enter
            Deliver(zone, DragDrop.DragLeaveEvent, data); // child leave
            Assert.Null(Host(zone));
            Deliver(zone, DragDrop.DragLeaveEvent, data); // outer leave
            Deliver(zone, DragDrop.DragEnterEvent, data);
            Assert.Equal("gogo", Host(zone)?.LastWord);
            ClearHost(zone);
            Deliver(zone, DragDrop.DropEvent, data);
            Assert.Equal("dogon", Host(zone)?.LastWord);
            ClearHost(zone);
            Deliver(zone, DragDrop.DragEnterEvent, data); // drop resets hover depth
            Assert.Equal("gogo", Host(zone)?.LastWord);
        }
        finally { window.Close(); Configure(false); }
    }

    [AvaloniaTheory]
    [InlineData(false, "Full", false)]
    [InlineData(true, "Off", false)]
    [InlineData(true, "Full", true)]
    public void ThemeOffMotionOffAndReducedMotionDoNotDecorateOrChangeDelivery(bool enabled, string motion, bool reduced)
    {
        Configure(enabled, motion, reduced);
        var zone = new Border();
        SakugaDropInteraction.SetEnabled(zone, true);
        var window = new Window { Width = 400, Height = 240, Content = zone };
        using var data = new DataTransfer();
        try
        {
            window.Show(); SettingsSidebarResizeTests.Flush(window);
            foreach (var routedEvent in new[] { DragDrop.DragEnterEvent, DragDrop.DragOverEvent, DragDrop.DragLeaveEvent, DragDrop.DropEvent })
            {
                var args = Deliver(zone, routedEvent, data);
                Assert.False(args.Handled);
                Assert.Equal(DragDropEffects.Copy, args.DragEffects);
                Assert.Null(Host(zone));
            }
        }
        finally { window.Close(); Configure(false); }
    }

    [AvaloniaFact]
    public void LiteDecoratesOnlyDeliveredDropNotHover()
    {
        Configure(motion: "Lite");
        var zone = new Border();
        SakugaDropInteraction.SetEnabled(zone, true);
        var window = new Window { Width = 400, Height = 240, Content = zone };
        using var data = new DataTransfer();
        try
        {
            window.Show(); SettingsSidebarResizeTests.Flush(window);
            Deliver(zone, DragDrop.DragEnterEvent, data);
            Assert.Null(Host(zone));
            Deliver(zone, DragDrop.DropEvent, data);
            Assert.Equal("dogon", Host(zone)?.LastWord);
        }
        finally { window.Close(); Configure(false); }
    }

    [AvaloniaFact]
    public void DisableDetachAndReattachResetHoverWithoutLosingNativeHandlers()
    {
        Configure();
        var zone = new Border();
        var window = new Window { Width = 400, Height = 240, Content = zone };
        using var data = new DataTransfer();
        int received = 0;
        zone.AddHandler(DragDrop.DropEvent, (_, _) => received++);
        try
        {
            window.Show(); SettingsSidebarResizeTests.Flush(window);
            Assert.False(SakugaDropInteraction.GetEnabled(zone));
            Deliver(zone, DragDrop.DropEvent, data);
            Assert.Null(Host(zone));
            SakugaDropInteraction.SetEnabled(zone, true);
            Deliver(zone, DragDrop.DragEnterEvent, data);
            Assert.Equal("gogo", Host(zone)?.LastWord);
            ClearHost(zone);
            window.Content = null;
            Deliver(zone, DragDrop.DropEvent, data);
            window.Content = zone;
            SettingsSidebarResizeTests.Flush(window);
            Assert.Null(Host(zone));
            Deliver(zone, DragDrop.DragEnterEvent, data); // detach discarded the previous depth
            Assert.Equal("gogo", Host(zone)?.LastWord);
            ClearHost(zone);
            SakugaDropInteraction.SetEnabled(zone, false);
            Deliver(zone, DragDrop.DragEnterEvent, data);
            Deliver(zone, DragDrop.DropEvent, data);
            Assert.Null(Host(zone));
            SakugaDropInteraction.SetEnabled(zone, true);
            SakugaDropInteraction.SetEnabled(zone, true); // idempotent
            Deliver(zone, DragDrop.DragEnterEvent, data);
            Assert.Equal("gogo", Host(zone)?.LastWord);
            ClearHost(zone);
            Deliver(zone, DragDrop.DragLeaveEvent, data); // exactly one matching leave
            Deliver(zone, DragDrop.DragEnterEvent, data);
            Assert.Equal("gogo", Host(zone)?.LastWord);
            Assert.Equal(3, received);
        }
        finally { window.Close(); Configure(false); }
    }

    [AvaloniaFact]
    public void NativeHandlerStillOwnsAcceptanceAndContentAfterAdapterWasAttached()
    {
        Configure();
        var label = new TextBlock { Text = "Waiting for native handler" };
        var zone = new Border { Child = label };
        SakugaDropInteraction.SetEnabled(zone, true);
        var panel = new StackPanel { Children = { zone } };
        var window = new Window { Width = 400, Height = 240, Content = panel };
        using var data = new DataTransfer();
        try
        {
            window.Show(); SettingsSidebarResizeTests.Flush(window);
            zone.AddHandler(DragDrop.DropEvent, (_, e) =>
            {
                e.Handled = true;
                e.DragEffects = DragDropEffects.Move;
                label.Text = "Native handler received delivery";
            });
            int bubbled = 0;
            panel.AddHandler(DragDrop.DropEvent, (_, e) =>
            {
                bubbled++;
                Assert.True(e.Handled);
                Assert.Equal(DragDropEffects.Move, e.DragEffects);
            }, RoutingStrategies.Bubble, handledEventsToo: true);
            var args = Deliver(zone, DragDrop.DropEvent, data);
            Assert.True(args.Handled);
            Assert.Equal(DragDropEffects.Move, args.DragEffects);
            Assert.Equal(1, bubbled);
            Assert.Same(label, zone.Child);
            Assert.Equal("Native handler received delivery", label.Text);
            Assert.Equal("dogon", Host(zone)?.LastWord);
            Thread.Sleep(520);
            Host(zone)!.TickForTest();
            SettingsSidebarResizeTests.Flush(window);
            Assert.False(Host(zone)!.IsScheduled);
            Assert.Equal("Native handler received delivery", label.Text); // no delayed demo 'done' state
        }
        finally { window.Close(); Configure(false); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void DeliveredDropDecoratesWithoutChangingNativeEventOrData(bool handled)
    {
        Configure();
        var zone = new Border();
        var panel = new StackPanel { Children = { zone } };
        var window = new Window { Width = 400, Height = 240, Content = panel };
        using var data = new DataTransfer();
        data.Add(DataTransferItem.CreateText("native-payload-not-a-processing-result"));
        int received = 0, bubbled = 0;
        zone.AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            received++;
            Assert.Same(data, e.DataTransfer);
            Assert.Equal(handled, e.Handled);
            Assert.Equal(DragDropEffects.Copy, e.DragEffects);
            Assert.Equal(KeyModifiers.Control, e.KeyModifiers);
        }, RoutingStrategies.Bubble, handledEventsToo: true);
        panel.AddHandler(DragDrop.DropEvent, (_, _) => bubbled++, RoutingStrategies.Bubble, handledEventsToo: true);
        try
        {
            window.Show(); SettingsSidebarResizeTests.Flush(window);
            SakugaDropInteraction.SetEnabled(zone, true);
            var args = Deliver(zone, DragDrop.DropEvent, data, handled);
            Assert.Equal(1, received);
            Assert.Equal(1, bubbled);
            Assert.Equal(handled, args.Handled);
            Assert.Equal(DragDropEffects.Copy, args.DragEffects);
            Assert.Same(data, args.DataTransfer);
            Assert.Equal("native-payload-not-a-processing-result", data.TryGetText());
            Assert.False(DragDrop.GetAllowDrop(zone)); // Opt-in decoration is not opt-in native acceptance.
            Assert.Equal("dogon", Host(zone)?.LastWord);
            Assert.False(Host(zone)!.IsHitTestVisible);
            SettingsSidebarResizeTests.Flush(window);
        }
        finally { window.Close(); Configure(false); }
    }
}
