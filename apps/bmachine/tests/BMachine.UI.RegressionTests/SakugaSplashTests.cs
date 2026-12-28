using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using BMachine.UI.Services;
using BMachine.UI.Views;
using BMachine.UI.ViewModels;
using Xunit;
namespace BMachine.UI.RegressionTests;
public class SakugaSplashTests
{
    [AvaloniaTheory]
    [InlineData(false)] [InlineData(true)]
    public void SavedStyleChoosesWholeSplashBeforeFirstShow(bool sakuga)
    {
        var app=Application.Current!;
        foreach(var t in ApplicationAppearance.SakugaTokens(false))app.Resources[t.Key]=t.Value;
        app.Resources["SakugaEnabled"]=sakuga;
        var window=new SplashWindow {DataContext=new SplashViewModel()};
        try
        {
            Assert.Equal(sakuga,window.FindControl<Border>("SakugaSplash")!.IsVisible);
            Assert.Equal(!sakuga,window.FindControl<Border>("StandardSplash")!.IsVisible);
            window.Show();SettingsSidebarResizeTests.Flush(window);
            if(sakuga) Assert.Equal(new Thickness(2),window.FindControl<Border>("SakugaSplash")!.BorderThickness);
        }
        finally{window.Close();app.Resources["SakugaEnabled"]=false;}
    }
}
