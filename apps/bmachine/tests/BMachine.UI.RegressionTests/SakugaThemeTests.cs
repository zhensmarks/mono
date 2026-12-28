using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using BMachine.UI.Services;
using Xunit;
namespace BMachine.UI.RegressionTests;
public class SakugaThemeTests
{
    [AvaloniaTheory] [InlineData(false)] [InlineData(true)]
    public async Task SelectionAndStartupKeepSakugaWhileColorModeRemainsIndependent(bool light)
    {
        var db = new FakeDatabase();
        var entitlement = await TestLicensedSakuga.CreateEntitlementAsync(db);
        var ctor = typeof(ThemeService).GetConstructor(new[] { typeof(BMachine.SDK.IDatabase), typeof(SakugaEntitlementService) });
        Assert.NotNull(ctor);
        var service = (ThemeService)ctor!.Invoke(new object[] { db, entitlement });
        AppearancePaletteService.ClearManual();
        try
        {
            service.SetTheme(light ? BMachine.SDK.ThemeVariantType.Light : BMachine.SDK.ThemeVariantType.Dark);
            await service.SetApplicationStyleAsync("Sakuga"); Assert.Equal("Sakuga", service.ApplicationStyle);
            // Tanpa palet tersimpan, default sekarang Akane (NormalizePalette(null)); lihat SakugaPaletteTests.
            Assert.Equal(new Thickness(2), Application.Current!.Resources["ApplicationControlOutline"]);
            Assert.Equal(light ? Color.Parse("#FBE2CF") : Color.Parse("#1F1124"), ((ISolidColorBrush)Application.Current.Resources["AppBackgroundBrush"]!).Color);
            var fresh = (ThemeService)ctor.Invoke(new object[] { db, entitlement }); await fresh.InitializeAsync(); Assert.Equal("Sakuga", fresh.ApplicationStyle);
            // Legacy values cannot revoke valid signed proof, but removing the proof must.
            await db.SetAsync("License.Sakuga.Code", ""); await fresh.InitializeAsync(); Assert.Equal("Sakuga", fresh.ApplicationStyle);
            await db.DeleteAsync(SakugaEntitlementService.LicenseKey);
            await fresh.InitializeAsync(); Assert.Equal("Default", fresh.ApplicationStyle);
        }
        finally { await service.SetApplicationStyleAsync("Default", false); AppearancePaletteService.ClearManual(); }
    }
}
