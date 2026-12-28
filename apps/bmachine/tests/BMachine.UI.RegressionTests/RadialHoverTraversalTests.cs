using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Styling;
using Avalonia.Threading;
using BMachine.UI.Messages;
using BMachine.UI.Models;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using CommunityToolkit.Mvvm.Messaging;
using Xunit;

namespace BMachine.UI.RegressionTests;

[Collection(RadialTestAppData.CollectionName)]
public sealed class RadialHoverTraversalTests
{
    private static readonly Size Wheel = new(320, 320);

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void CustomGroupKeepsSameFanAlongOwnerAndItemCrossings(bool dense)
    {
        using var appData = RadialTestAppData.Create();
        var group = Group("Custom", 0);
        var vm = Create(group, new RadialMenuItem { FullName = "Neighbor", Angle = 45 });
        try
        {
            Hover(vm, 72, 0);
            WaitUntil(() => vm.HasOuterRing);
            var fan = vm.SubmenuItems.ToArray();
            Assert.Equal(new[] { 270d, 315d, 0d, 45d, 90d }, fan.Select(i => i.Angle));

            // A straight line from the owner to the east petal crosses the next inner slot.
            Cross(vm, Polar(72, 0), Polar(128, 90), fan, dense ? 16 : 2);
            Assert.Same(fan[4], vm.HighlightedItem);
            AssertOnlyOuterHighlighted(vm, fan[4]);

            // Taking the chord to the opposite petal crosses two inner sectors and the hub.
            Cross(vm, Polar(128, 90), Polar(128, 270), fan, dense ? 16 : 2);
            AssertOnlyOuterHighlighted(vm, fan[0]);
        }
        finally { vm.IsVisible = false; vm.ResetPage(); }
    }

    [AvaloniaFact]
    public void DocFanSurvivesGapAndCanceledCloseButExpiresOnSustainedLeave()
    {
        using var appData = RadialTestAppData.Create();
        var messenger = new StrongReferenceMessenger();
        messenger.Register<GetDocTabsRequestMessage>(new object(), (_, message) => message.Reply(
            new[] { new DocTabSnapshot("one", 1, "First"), new DocTabSnapshot("two", 2, "Second") }));
        var doc = new RadialMenuItem { Angle = 315, ScriptPath = "SEND-TEXT.jsx", HasSubmenu = true };
        var vm = new RadialMenuViewModel(null, messenger: messenger) { IsVisible = true };
        vm.VisibleItems.Clear();
        vm.VisibleItems.Add(doc);
        try
        {
            Hover(vm, 72, 315);
            WaitUntil(() => vm.HasOuterRing);
            var fan = vm.SubmenuItems.ToArray();
            Assert.Equal(new[] { "one", "two" }, fan.Select(i => i.TabId));
            Hover(vm, 90, 343); // gap in the inner ring, leading to the second DOC petal
            Assert.Equal(fan, vm.SubmenuItems);
            Pump(60);
            Hover(vm, 128, 337.5);
            Pump(350);
            AssertOnlyOuterHighlighted(vm, fan[1]);

            Hover(vm, 160, 315); // outside the wheel
            Assert.Null(vm.HighlightedItem);
            Assert.Equal(fan, vm.SubmenuItems);
            Hover(vm, 72, 315); // return to the same owner without rebuilding the fan
            Pump(350);
            Assert.Same(doc, vm.HighlightedItem);
            Assert.Equal(fan, vm.SubmenuItems);
            Hover(vm, 128, 315); // follow the exact seam between the two petals
            Pump(350);
            Assert.Equal(fan, vm.SubmenuItems);
            Assert.All(vm.VisibleItems, inner => Assert.False(inner.IsHighlighted));

            Hover(vm, 128, 120); // empty outer arc, not a petal
            Assert.Null(vm.HighlightedItem);
            WaitUntil(() => !vm.HasOuterRing);
            Assert.All(fan, item => Assert.False(item.IsHighlighted));
        }
        finally
        {
            vm.IsVisible = false;
            vm.ResetPage();
        }
    }

    [AvaloniaFact]
    public void BriefPassOverAnotherOwnerDoesNotSwitchButDwellingDoes()
    {
        using var appData = RadialTestAppData.Create();
        var first = Group("Custom", 0);
        var toolbox = new RadialMenuItem { Angle = 45, ScriptPath = "psdbucin_v3.pyw", HasSubmenu = true };
        var vm = Create(first, toolbox);
        try
        {
            Hover(vm, 72, 0);
            WaitUntil(() => vm.HasOuterRing);
            var fan = vm.SubmenuItems.ToArray();
            Hover(vm, 72, 45);
            Assert.Equal(fan, vm.SubmenuItems);
            Hover(vm, 128, 45);
            Pump(350);
            AssertOnlyOuterHighlighted(vm, fan[3]);

            Hover(vm, 72, 45);
            WaitUntil(() => vm.SubmenuItems.Any(item => item.ToolboxTarget.HasValue));
            Assert.All(vm.SubmenuItems, item => Assert.NotNull(item.ToolboxTarget));
        }
        finally { vm.IsVisible = false; vm.ResetPage(); }
    }

    [AvaloniaFact]
    public void NativeWindowCanMoveAcrossInnerGapIntoOuterPetal()
    {
        using var appData = RadialTestAppData.Create();
        var vm = Create();
        var window = new RadialMenuWindow { DataContext = vm };
        try
        {
            window.Show();
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            vm.VisibleItems.Clear();
            vm.VisibleItems.Add(Group("Custom", 0));
            window.MouseMove(Polar(72, 0));
            WaitUntil(() => vm.HasOuterRing);
            var fan = vm.SubmenuItems.ToArray();
            window.MouseMove(Polar(80, 32));
            Assert.Equal(fan, vm.SubmenuItems);
            window.MouseMove(Polar(128, 45));
            AssertOnlyOuterHighlighted(vm, fan[3]);
            window.MouseUp(Polar(0, 0), MouseButton.Left);
            Assert.False(vm.HasOuterRing);
            Assert.Null(vm.HighlightedItem);
        }
        finally { window.Close(); vm.IsVisible = false; vm.ResetPage(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void NativeClickAndScreenReleasePickAtActualCoordinates(bool click)
    {
        using var appData = RadialTestAppData.Create();
        var vm = Create();
        var window = new RadialMenuWindow { DataContext = vm };
        var launcher = new RadialMenuItem { Angle = 45, ScriptPath = "psdbucin_v3.pyw", HasSubmenu = true };
        ToolboxWindow? opened = null;
        using var observer = Window.WindowOpenedEvent.AddClassHandler<ToolboxWindow>((toolbox, _) => opened = toolbox);
        var closeCount = 0;
        vm.RequestClose += () => { closeCount++; window.Hide(); };
        // The headless stub font backend cannot load the navigation font.
        var fontFallback = new Avalonia.Styling.Style(s => s.OfType<TextBlock>().Class("navLabel"))
        {
            Setters = { new Avalonia.Styling.Setter(TextBlock.FontFamilyProperty, Avalonia.Media.FontFamily.Default) }
        };
        Application.Current!.Styles.Add(fontFallback);
        try
        {
            window.Show();
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            vm.VisibleItems.Clear();
            vm.VisibleItems.Add(launcher);
            window.MouseMove(Polar(72, 45));
            WaitUntil(() => vm.HasOuterRing);
            var target = Assert.Single(vm.SubmenuItems, i => i.ToolboxTarget == ToolboxTab.MantraGanda);
            var point = Polar(128, target.Angle);
            if (click)
            {
                window.MouseDown(point, MouseButton.Left);
                window.MouseUp(point, MouseButton.Left);
            }
            else
            {
                var previous = Assert.Single(vm.SubmenuItems, i => i.ToolboxTarget == ToolboxTab.MantraNama);
                window.MouseMove(Polar(128, previous.Angle));
                Assert.Same(previous, vm.HighlightedItem);
                // No move to the final petal: the release position must be hit-tested.
                window.UpdateScreenPointer(window.PointToScreen(point), isRelease: true);
            }
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(1, closeCount);
            Assert.False(window.IsVisible);
            Assert.False(vm.HasOuterRing);
            Assert.Null(vm.HighlightedItem);
            Assert.NotNull(opened);
            Assert.Equal(ToolboxTab.MantraGanda, Assert.IsType<ToolboxViewModel>(opened!.DataContext).CurrentTab);
        }
        finally
        {
            opened?.Close();
            window.Close();
            Application.Current.Styles.Remove(fontFallback);
        }
    }

    [AvaloniaFact]
    public void EscapeClearsAnOpenFanAndCancelsPendingDwellAcrossReopen()
    {
        using var appData = RadialTestAppData.Create();
        var vm = Create();
        var window = new RadialMenuWindow { DataContext = vm };
        try
        {
            window.Show();
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            vm.VisibleItems.Clear();
            vm.VisibleItems.Add(Group("First", 0));
            vm.VisibleItems.Add(Group("Second", 45));
            window.MouseMove(Polar(72, 0));
            WaitUntil(() => vm.HasOuterRing);
            window.MouseMove(Polar(72, 45));
            Assert.True(vm.HasOuterRing);
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Assert.False(window.IsVisible);
            Assert.False(vm.IsVisible);
            Assert.False(vm.HasOuterRing);
            Assert.Null(vm.HighlightedItem);
            window.Show();
            Pump(400);
            Assert.False(vm.HasOuterRing);
            Assert.Null(vm.HighlightedItem);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void PassingThroughMoreDoesNotTurnThePageButDwellingDoes()
    {
        using var appData = RadialTestAppData.Create();
        var vm = Create();
        vm.ActionItems.Clear();
        vm.ActionItems.Add(Group("Custom", 0));
        for (int i = 0; i < 7; i++) vm.ActionItems.Add(new RadialMenuItem { FullName = $"Item {i}" });
        vm.ResetPage();
        try
        {
            Hover(vm, 72, 0);
            WaitUntil(() => vm.HasOuterRing);
            Hover(vm, 72, 180);
            Assert.Equal(0, vm.CurrentPage);
            Assert.True(vm.HasOuterRing);
            Hover(vm, 128, 90);
            Pump(350);
            Assert.Equal(0, vm.CurrentPage);
            Assert.True(vm.HasOuterRing);
            Hover(vm, 72, 180);
            WaitUntil(() => vm.CurrentPage == 1);
            Assert.False(vm.HasOuterRing);
            Assert.Null(vm.HighlightedItem);
            Pump(425);
            Hover(vm, 72, 180);
            Assert.Equal(0, vm.CurrentPage);
        }
        finally { vm.IsVisible = false; vm.ResetPage(); }
    }

    private static RadialMenuItem Group(string name, double angle) => new()
    {
        FullName = name, Angle = angle, IsGroupSubmenu = true,
        GroupMembers = new() { "a.jsx", "b.jsx", "c.jsx", "d.jsx", "e.jsx" },
        GroupSubmenuLabels = new() { "A", "B", "C", "D", "E" }
    };

    private static RadialMenuViewModel Create(params RadialMenuItem[] items)
    {
        var vm = new RadialMenuViewModel(null) { IsVisible = true };
        vm.VisibleItems.Clear();
        foreach (var item in items) vm.VisibleItems.Add(item);
        return vm;
    }

    private static void Cross(RadialMenuViewModel vm, Point from, Point to, RadialMenuItem[] fan, int steps)
    {
        for (var i = 1; i <= steps; i++)
        {
            double t = (double)i / steps;
            vm.UpdateHighlight(new Point(from.X + (to.X - from.X) * t, from.Y + (to.Y - from.Y) * t), Wheel);
            Assert.Equal(fan, vm.SubmenuItems);
        }
    }

    private static void AssertOnlyOuterHighlighted(RadialMenuViewModel vm, RadialMenuItem item)
    {
        Assert.Same(item, vm.HighlightedItem);
        Assert.Same(item, Assert.Single(vm.SubmenuItems, candidate => candidate.IsHighlighted));
        Assert.DoesNotContain(vm.VisibleItems, inner => inner.IsHighlighted);
        Assert.False(vm.IsWedgeVisible);
    }

    private static void Hover(RadialMenuViewModel vm, double radius, double angle) => vm.UpdateHighlight(Polar(radius, angle), Wheel);

    private static Point Polar(double radius, double angle)
    {
        var radians = angle * Math.PI / 180;
        return new Point(160 + radius * Math.Sin(radians), 160 - radius * Math.Cos(radians));
    }

    private static void Pump(int ms)
    {
        using var timeout = new CancellationTokenSource(ms);
        Dispatcher.UIThread.MainLoop(timeout.Token);
    }

    private static void WaitUntil(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(2000);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(10) };
        timer.Tick += (_, _) => { if (condition()) timeout.Cancel(); };
        timer.Start();
        try { Dispatcher.UIThread.MainLoop(timeout.Token); }
        finally { timer.Stop(); }
        Assert.True(condition());
    }
}
