using BMachine.SDK;
using BMachine.UI.Services;
using Xunit;

namespace BMachine.UI.RegressionTests;

/// <summary>Owner-issued public license for a synthetic PC; no issuer key or app bypass.</summary>
internal static class TestLicensedSakuga
{
    internal const string MachineId = "interop-test-pc";
    internal const string Token = "SAKUGA2.eyJ2ZXJzaW9uIjoyLCJmZWF0dXJlIjoic2FrdWdhIiwibWFjaGluZSI6IkMxNTg5NEY0MEMyODY3NDRFRjJFRjU5NkY2RURCNUFFNDhDNDExRDI5NkI1QjE3QTgzNTE2NkREQTM5NjBCMTkiLCJpc3N1ZWQiOiIyMDI2LTEyLTIxVDE0OjQ1OjEwLjkwNjQ4MSswMDowMCJ9.DcP2b8usXGt1-CB_n_ggwCh3nPfJD5Nu6LivM6ozOGUECtcRLNV22h8TSVRZFwkUXgytIgJi-fWgP6_pi3pJdw";

    internal static async Task<SakugaEntitlementService> CreateEntitlementAsync(IDatabase database)
    {
        var entitlement = new SakugaEntitlementService(database, () => MachineId);
        Assert.True(await entitlement.ActivateAsync(Token));
        Assert.True(await entitlement.RevalidateAsync());
        return entitlement;
    }

    internal static async Task<ThemeService> CreateThemeAsync(IDatabase? database = null)
    {
        database ??= new FakeDatabase();
        return new ThemeService(database, await CreateEntitlementAsync(database));
    }
}
