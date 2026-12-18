using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using BMachine.UI.Controls;
using BMachine.UI.Services;
using CommunityToolkit.Mvvm.Input;
using Xunit;

namespace BMachine.UI.RegressionTests;
public class SakugaSfxVarietyTests
{
    [AvaloniaTheory]
    [InlineData("primary", "don")]
    [InlineData("secondary", "pon")]
    [InlineData("TrelloBoardTab", "shun")]
    [InlineData("sakugaCopy", "kachi")]
    public async Task NativeClickSelectsOriginalWordWithoutChangingCommand(string style, string expected)
    {
        var db = new FakeDatabase(); var e = new SakugaEntitlementService(db, () => "", "test-secret-jangan-dipakai-rilis");
        await e.ActivateAsync("SAKUGA-ADMIN-XMYD-9RWA"); var theme = new ThemeService(db,e);
        await theme.SetApplicationStyleAsync("Sakuga",false);
        Application.Current!.Resources["SakugaMotion"]="Full";
        Application.Current.Resources["SakugaReducedMotion"]=false;
        int clicks=0;
        Button button=style=="TrelloBoardTab" ? new RadioButton() : new Button();
        button.Content="Action"; button.Width=100; button.Height=40; button.Command=new RelayCommand(()=>clicks++);
        button.Classes.Add(style);
        var window=new Window { Width=500, Height=300, Content=button }; window.Show();
        try
        {
            SettingsSidebarResizeTests.Flush(window);
            var p=button.TranslatePoint(new Point(30,20),window)!.Value;
            window.MouseDown(p,MouseButton.Left); window.MouseUp(p,MouseButton.Left);
            var host=AdornerLayer.GetAdornerLayer(button)!.Children.OfType<SakugaFxHost>().Single();
            var word=host.GetType().GetProperty("LastWord"); Assert.NotNull(word);
            Assert.Equal(expected,word!.GetValue(host)); Assert.Equal(1,clicks);
            SettingsSidebarResizeTests.Flush(window);
            Assert.True(host.IsScheduled); Assert.False(host.IsHitTestVisible);
        }
        finally { window.Close(); await theme.SetApplicationStyleAsync("Default",false); }
    }
}
