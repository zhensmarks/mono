using System.Reflection;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using BMachine.UI.Controls;
using Xunit;

namespace BMachine.UI.AvatarPixelTests;

public class SakugaTravelCleanupTests
{
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

    // Fault injection at the IDisposable seam: no claim that a normal Avalonia
    // opacity binding causes resource notifications. Bound reentry to one callback
    // so a regression fails assertions rather than overflowing the test host.
    [AvaloniaFact]
    public void CleanupDisposesBindingOnceWhenDisposalReentersResourceChange()
    {
        var target = new Slider(); // Detached target makes Allowed false.
        var travel = new SakugaTravel();
        var type = typeof(SakugaTravel);
        type.GetField("_target", Private)!.SetValue(travel, target);
        var resourceChange = type.GetMethod("ResourceChange", Private)!;
        var binding = new ReentrantBinding(() => resourceChange.Invoke(travel, new object?[] { target, EventArgs.Empty }));
        type.GetField("_hide", Private)!.SetValue(travel, binding);

        var end = type.GetMethod("End", Private)!;
        end.Invoke(travel, null);
        end.Invoke(travel, null);

        Assert.Equal(1, binding.Disposals);
        Assert.Null(type.GetField("_target", Private)!.GetValue(travel));
        Assert.Null(type.GetField("_hide", Private)!.GetValue(travel));
    }

    private sealed class ReentrantBinding(Action callback) : IDisposable
    {
        public int Disposals { get; private set; }
        public void Dispose()
        {
            if (++Disposals == 1) callback();
        }
    }
}
