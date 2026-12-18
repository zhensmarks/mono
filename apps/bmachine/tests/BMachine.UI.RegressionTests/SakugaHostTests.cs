using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using BMachine.UI.Services;
using Xunit;
namespace BMachine.UI.RegressionTests;
public class SakugaHostTests
{
    [AvaloniaFact]
    public async Task NativeHostStartsOnlyOnReactionAndCancelsAfterStyleSwitch()
    {
        var db = new FakeDatabase(); var e = new SakugaEntitlementService(db, () => "", "test-secret-jangan-dipakai-rilis");
        Assert.True(await e.ActivateAsync("SAKUGA-ADMIN-XMYD-9RWA"));
        var theme = new ThemeService(db, e); await theme.SetApplicationStyleAsync("Sakuga", false);
        Application.Current!.Resources["SakugaMotion"] = "Full";
        var type = typeof(ThemeService).Assembly.GetType("BMachine.UI.Controls.SakugaFxHost"); Assert.NotNull(type);
        var host = (Control)Activator.CreateInstance(type!)!;
        var window = new Window { Content = host, Width = 500, Height = 300 }; window.Show();
        try
        {
            Assert.False((bool)type!.GetProperty("IsScheduled")!.GetValue(host)!);
            Assert.True((bool)type.GetMethod("Trigger")!.Invoke(host, new object[] { new Point(100,100), true })!);
            Assert.True((bool)type.GetProperty("IsScheduled")!.GetValue(host)!);
            Application.Current!.Resources["SakugaReducedMotion"] = true;
            type.GetMethod("TickForTest")!.Invoke(host, null);
            Assert.False((bool)type.GetProperty("IsScheduled")!.GetValue(host)!);
            Application.Current.Resources["SakugaReducedMotion"] = false;
            await theme.SetApplicationStyleAsync("Default", false);
            type.GetMethod("TickForTest")!.Invoke(host, null);
            Assert.False((bool)type.GetProperty("IsScheduled")!.GetValue(host)!);
        }
        finally { window.Close(); await theme.SetApplicationStyleAsync("Default", false); }
    }
}
