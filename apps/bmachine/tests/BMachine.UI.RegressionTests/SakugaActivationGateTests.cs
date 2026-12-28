using BMachine.UI.Services;
using Xunit;
namespace BMachine.UI.RegressionTests;
public class SakugaActivationGateTests
{
    [Avalonia.Headless.XUnit.AvaloniaFact]
    public async Task MissingTamperedOrWrongMachineLicenseCannotUnlockTheme()
    {
        var db=new FakeDatabase();
        var entitlement=new SakugaEntitlementService(db,()=>"test-pc");
        Assert.False(await entitlement.RevalidateAsync());
        Assert.False(await entitlement.ActivateAsync("SAKUGA2.bad.bad"));
        var theme=new ThemeService(db,entitlement);
        await theme.SetApplicationStyleAsync("Sakuga");
        Assert.Equal("Default",theme.ApplicationStyle);
    }
    [Fact]
    public void PythonIssuerMatchesProductionPublicVerifier()
    {
        const string token = TestLicensedSakuga.Token;
        var publicType=typeof(SakugaSignedLicense).Assembly.GetType("BMachine.UI.Services.SakugaLicensePublicKey")!;
        var pem=(string)publicType.GetField("Pem",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic)!.GetRawConstantValue()!;
        Assert.True(SakugaSignedLicense.Validate(token,"interop-test-pc",pem));
        Assert.False(SakugaSignedLicense.Validate(token,"another-pc",pem));
    }
}
