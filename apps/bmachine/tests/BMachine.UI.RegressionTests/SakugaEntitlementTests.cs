using BMachine.UI.Services;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class SakugaEntitlementTests
{
    [Fact]
    public async Task EmptyAndLegacyEntitlementsCannotActivateSakuga()
    {
        var db = new FakeDatabase();
        var service = new SakugaEntitlementService(db, () => TestLicensedSakuga.MachineId);
        Assert.False(service.IsLicensed);
        Assert.False(await service.RevalidateAsync());
        await db.SetAsync("License.Sakuga", "1");
        await db.SetAsync("License.Sakuga.Kind", "admin");
        await db.SetAsync("License.Sakuga.Code", "SAKUGA-ADMIN-XMYD-9RWA");
        Assert.False(await service.RevalidateAsync());
        Assert.False(await service.ActivateAsync("SAKUGA-ADMIN-XMYD-9RWA"));
        Assert.False(service.IsLicensed);
        Assert.Null(await db.GetAsync<string>(SakugaEntitlementService.LicenseKey));
    }

    [Fact]
    public async Task SignedEntitlementSurvivesRestartButNotCopyToAnotherPcOrRemoval()
    {
        var db = new FakeDatabase();
        var service = await TestLicensedSakuga.CreateEntitlementAsync(db);
        Assert.True(service.IsLicensed);
        Assert.Equal(TestLicensedSakuga.Token, await db.GetAsync<string>(SakugaEntitlementService.LicenseKey));
        var restarted = new SakugaEntitlementService(db, () => TestLicensedSakuga.MachineId);
        Assert.False(restarted.IsLicensed);
        Assert.True(await restarted.RevalidateAsync());
        var copied = new SakugaEntitlementService(db, () => "another-pc");
        Assert.False(await copied.RevalidateAsync());
        Assert.False(await copied.ActivateAsync(TestLicensedSakuga.Token));
        await db.DeleteAsync(SakugaEntitlementService.LicenseKey);
        Assert.False(await restarted.RevalidateAsync());
        Assert.False(restarted.IsLicensed);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task SignedEntitlementRequiresMachineIdentity(string identity)
    {
        var db = new FakeDatabase();
        await db.SetAsync(SakugaEntitlementService.LicenseKey, TestLicensedSakuga.Token);
        var service = new SakugaEntitlementService(db, () => identity);
        Assert.False(await service.RevalidateAsync());
        Assert.False(await service.ActivateAsync(TestLicensedSakuga.Token));
        Assert.False(service.IsLicensed);
    }
}
