using Avalonia;
using Avalonia.Headless.XUnit;
using Xunit;
namespace BMachine.UI.RegressionTests;
public class SakugaFxTests
{
    [AvaloniaFact]
    public void ReactionsAreBoundedAndStopAtRestAndRespectMotion()
    {
        var type = typeof(BMachine.UI.Services.ThemeService).Assembly.GetType("BMachine.UI.Controls.SakugaFxState"); Assert.NotNull(type);
        var state = Activator.CreateInstance(type!)!;
        var add = type!.GetMethod("TryAdd")!;
        bool Add(string mode, bool reduced, bool important, double time) => (bool)add.Invoke(state, new object[] { new Point(50, 50), mode, reduced, important, time })!;
        int Count() => (int)type.GetProperty("Count")!.GetValue(state)!;
        Assert.False(Add("Off", false, true, 0)); Assert.False(Add("Full", true, true, 0)); Assert.False(Add("Lite", false, false, 0));
        Assert.True(Add("Full", false, false, 0)); Assert.False(Add("Full", false, false, 40));
        Assert.True(Add("Lite", false, true, 120)); Assert.False(Add("Full", false, true, 240)); Assert.Equal(2, Count());
        type.GetMethod("Advance")!.Invoke(state, new object[] { 1000d }); Assert.Equal(0, Count());
        Assert.True(Add("Full", false, true, 1100)); type.GetMethod("Clear")!.Invoke(state, null); Assert.Equal(0, Count());
    }
}
