using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using BMachine.UI.Services;
using Xunit;
namespace BMachine.UI.RegressionTests;
public class SakugaToggleTests
{
    [AvaloniaTheory]
    [InlineData("Off", false)]
    [InlineData("Full", true)]
    public async Task NativeToggleUsesSharedPaintedAtlasAndImmediateCheckedState(string motion, bool reduced)
    {
        var db=new FakeDatabase(); var e=new SakugaEntitlementService(db,()=>"","test-secret-jangan-dipakai-rilis"); await e.ActivateAsync("SAKUGA-ADMIN-XMYD-9RWA"); var theme=new ThemeService(db,e); await theme.SetApplicationStyleAsync("Sakuga",false);
        Application.Current!.Resources["SakugaMotion"]=motion;
        Application.Current.Resources["SakugaReducedMotion"]=reduced;
        var type=typeof(ThemeService).Assembly.GetType("BMachine.UI.Controls.SakugaToggleVisual"); Assert.NotNull(type);
        var toggle=new ToggleSwitch { Content="Enable", IsChecked=false }; var window=new Window { Content=toggle, Width=500,Height=250 }; window.Show();
        try
        {
            SettingsSidebarResizeTests.Flush(window);
            var layer=AdornerLayer.GetAdornerLayer(toggle)!;
            var visual=layer.Children.OfType<Control>().Single(c=>c.GetType()==type);
            toggle.IsChecked=true; SettingsSidebarResizeTests.Flush(window);
            Assert.Equal(42,type!.GetProperty("Frame")!.GetValue(visual));
            Assert.False((bool)type.GetProperty("IsScheduled")!.GetValue(visual)!);
            Assert.True(toggle.IsChecked);
            if (!reduced)
            {
                Application.Current.Resources["SakugaMotion"]="Full";
                toggle.IsChecked=false;
                Assert.True((bool)type.GetProperty("IsScheduled")!.GetValue(visual)!);
                Application.Current.Resources["SakugaReducedMotion"]=true;
                type.GetMethod("Tick", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(visual,null);
                Assert.Equal(0,type.GetProperty("Frame")!.GetValue(visual));
                Assert.False((bool)type.GetProperty("IsScheduled")!.GetValue(visual)!);
            }
        }
        finally {window.Close();await theme.SetApplicationStyleAsync("Default",false);}
    }
}
