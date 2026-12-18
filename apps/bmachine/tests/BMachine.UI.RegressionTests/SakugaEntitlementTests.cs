using Avalonia.Headless.XUnit;
using BMachine.UI.Services;
using Xunit;
namespace BMachine.UI.RegressionTests;
public class SakugaEntitlementTests
{
    [AvaloniaFact]
    public async Task GateRevalidatesStoredCodeRatherThanFlagAndSurvivesFreshService()
    {
        var db = new FakeDatabase();
        var type = typeof(ThemeService).Assembly.GetType("BMachine.UI.Services.SakugaEntitlementService");
        Assert.NotNull(type);
        var service = Activator.CreateInstance(type!, db, new Func<string>(() => "AAAAAAAA-1111-2222-3333-444444444444"), "test-secret-jangan-dipakai-rilis")!;
        async Task<bool> Refresh() => await (Task<bool>)type!.GetMethod("RevalidateAsync")!.Invoke(service, null)!;
        await db.SetAsync("License.Sakuga", "1"); Assert.False(await Refresh());
        var activate = (Task<bool>)type!.GetMethod("ActivateAsync")!.Invoke(service, new object[] { "SAKUGA-9QPJ-ZZTG-Z9EG" })!;
        Assert.True(await activate); Assert.True(await Refresh());
        Assert.Equal("buyer", await db.GetAsync<string>("License.Sakuga.Kind"));
        var copied = Activator.CreateInstance(type!, db, new Func<string>(() => "OTHER"), "test-secret-jangan-dipakai-rilis")!;
        Assert.False(await (Task<bool>)type.GetMethod("RevalidateAsync")!.Invoke(copied, null)!);
        await db.SetAsync("License.Sakuga.Kind", "unknown"); Assert.False(await Refresh());
    }
}
