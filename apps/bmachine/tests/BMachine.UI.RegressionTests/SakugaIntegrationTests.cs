using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using BMachine.UI.Controls;
using BMachine.UI.Services;
using Xunit;
namespace BMachine.UI.RegressionTests;
public class SakugaIntegrationTests
{
    [AvaloniaFact]
    public async Task GlobalNativeButtonStyleInstallsHostWithoutReplacingCommand()
    {
        var db = new FakeDatabase(); var e = new SakugaEntitlementService(db, () => "", "test-secret-jangan-dipakai-rilis");
        await e.ActivateAsync("SAKUGA-ADMIN-XMYD-9RWA"); var theme = new ThemeService(db,e); await theme.SetApplicationStyleAsync("Sakuga",false);
        Application.Current!.Resources["SakugaMotion"] = "Full";
        int clicks=0; var button = new Button { Content="Run", Width=100, Height=40, Command=new CommunityToolkit.Mvvm.Input.RelayCommand(()=>clicks++) }; button.Classes.Add("secondary");
        var window=new Window { Width=500, Height=300, Content=button }; window.Show();
        try
        {
            SettingsSidebarResizeTests.Flush(window);
            var p=button.TranslatePoint(new Point(30,20),window)!.Value; window.MouseDown(p,MouseButton.Left); window.MouseUp(p,MouseButton.Left);
            Assert.Equal(1,clicks);
            var host=AdornerLayer.GetAdornerLayer(button)!.Children.OfType<SakugaFxHost>().Single(); Assert.True(host.IsScheduled);
            SettingsSidebarResizeTests.Flush(window); Assert.True(host.Bounds.Width >= 400, $"Overlay width {host.Bounds.Width}"); Assert.False(host.IsHitTestVisible);
            await theme.SetApplicationStyleAsync("Default",false); host.TickForTest(); Assert.False(host.IsScheduled); window.Close(); Assert.False(host.IsScheduled);
        }
        finally { window.Close(); await theme.SetApplicationStyleAsync("Default",false); }
    }
}
