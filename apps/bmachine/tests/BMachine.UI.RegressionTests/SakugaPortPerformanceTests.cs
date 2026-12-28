using System.Diagnostics;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using BMachine.UI.Controls;
using BMachine.UI.Services;
using Xunit;
namespace BMachine.UI.RegressionTests;
public class SakugaPortPerformanceTests
{
    [AvaloniaFact]
    public async Task ThemeCyclesKeepControlsFunctionalAndMeasureRetainedProcessMemory()
    {
        var service = await TestLicensedSakuga.CreateThemeAsync();
        var panel = new StackPanel();
        for (int i=0;i<40;i++) panel.Children.Add(new Button { Content="Action " + i, Classes={"secondary"} });
        var toggle = new ToggleSwitch { Content="Vector toggle" }; panel.Children.Add(toggle);
        var window = new Window { Width=640, Height=480, Content=new ScrollViewer {Content=panel} };
        window.Styles.Add(new StyleInclude(new Uri("avares://BMachine.UI/")) { Source=new Uri("avares://BMachine.UI/Styles/SakugaControls.axaml") });
        window.Resources["FontPrimary"]=FontFamily.Default;
        var samples=new List<object>();
        using var process=Process.GetCurrentProcess();
        void Sample(string phase,double ms=0) {process.Refresh();samples.Add(new {phase, elapsedMs=ms, workingSet=process.WorkingSet64, privateBytes=process.PrivateMemorySize64, managed=GC.GetTotalMemory(false)});}
        window.Show();
        try
        {
            for(int i=0;i<3;i++){await service.SetApplicationStyleAsync("Sakuga",false);SettingsSidebarResizeTests.Flush(window);await service.SetApplicationStyleAsync("Default",false);SettingsSidebarResizeTests.Flush(window);}
            Sample("warm-default");
            for(int i=0;i<20;i++)
            {
                var clock=Stopwatch.StartNew();
                await service.SetApplicationStyleAsync("Sakuga",false);SettingsSidebarResizeTests.Flush(window);
                Assert.Equal(new Thickness(2),((Button)panel.Children[0]).BorderThickness);
                toggle.IsChecked=i%2==0;
                await service.SetApplicationStyleAsync("Default",false);SettingsSidebarResizeTests.Flush(window);
                Sample("cycle-"+i,clock.Elapsed.TotalMilliseconds);
            }
            await service.SetApplicationStyleAsync("Sakuga",false);SettingsSidebarResizeTests.Flush(window);Sample("sakuga-settled");
            Application.Current!.Resources["SakugaReducedMotion"]=true;
            toggle.IsChecked=true;SettingsSidebarResizeTests.Flush(window);
            var host=new SakugaFxHost(); Assert.False(host.Trigger(default,true));
            if(Environment.GetEnvironmentVariable("BMACHINE_SAKUGA_PERF") is {Length:>0} path) File.WriteAllText(path,JsonSerializer.Serialize(samples));
        }
        finally {window.Close(); await service.SetApplicationStyleAsync("Default",false);}
    }
}
