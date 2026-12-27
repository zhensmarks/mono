using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using BMachine.UI.Services;
using Xunit;

namespace BMachine.UI.RegressionTests;

public sealed class UiDebouncedActionTests
{
    [AvaloniaFact]
    public async Task RapidSchedulesCoalesceAndFlushRunsPendingCallbackOnce()
    {
        var runs = 0;
        using var debounce = new UiDebouncedAction(() => runs++, TimeSpan.FromMilliseconds(70));

        debounce.Schedule();
        debounce.Schedule();
        debounce.Schedule();
        Assert.True(debounce.IsPending);

        for (var i = 0; i < 50 && runs == 0; i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(20);
        }

        Assert.Equal(1, runs);
        Assert.False(debounce.IsPending);

        debounce.Schedule();
        Assert.True(debounce.Flush());
        Assert.Equal(2, runs);
        Assert.False(debounce.IsPending);

        debounce.Schedule();
        debounce.Cancel();
        for (var i = 0; i < 8; i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(20);
        }
        Assert.Equal(2, runs);
    }
}
