using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using BMachine.UI.Services;
using Xunit;
namespace BMachine.UI.RegressionTests;
public class SakugaThemeTests
{
    [AvaloniaTheory] [InlineData(false)] [InlineData(true)]
    public async Task SelectionAndStartupGatePremiumWhileColorModeRemainsIndependent(bool light)
    {
        var db = new FakeDatabase();
        var entitlement = new SakugaEntitlementService(db, () => "AAAAAAAA-1111-2222-3333-444444444444", "test-secret-jangan-dipakai-rilis");
        var ctor = typeof(ThemeService).GetConstructor(new[] { typeof(BMachine.SDK.IDatabase), typeof(SakugaEntitlementService) });
        Assert.NotNull(ctor);
        var service = (ThemeService)ctor!.Invoke(new object[] { db, entitlement });
        AppearancePaletteService.ClearManual();
        try
        {
            service.SetTheme(light ? BMachine.SDK.ThemeVariantType.Light : BMachine.SDK.ThemeVariantType.Dark);
            await service.SetApplicationStyleAsync("Sakuga"); Assert.Equal("Default", service.ApplicationStyle);
            Assert.True(await entitlement.ActivateAsync("SAKUGA-9QPJ-ZZTG-Z9EG"));
            await service.SetApplicationStyleAsync("Sakuga"); Assert.Equal("Sakuga", service.ApplicationStyle);
            Assert.Equal(new Thickness(2), Application.Current!.Resources["ApplicationControlOutline"]);
            Assert.Equal(light ? Color.Parse("#F8F2FF") : Color.Parse("#221B30"), ((ISolidColorBrush)Application.Current.Resources["AppBackgroundBrush"]!).Color);
            var fresh = (ThemeService)ctor.Invoke(new object[] { db, entitlement }); await fresh.InitializeAsync(); Assert.Equal("Sakuga", fresh.ApplicationStyle);
            await db.SetAsync("License.Sakuga.Code", ""); await fresh.InitializeAsync(); Assert.Equal("Default", fresh.ApplicationStyle);
        }
        finally { await service.SetApplicationStyleAsync("Default", false); AppearancePaletteService.ClearManual(); }
    }
}
