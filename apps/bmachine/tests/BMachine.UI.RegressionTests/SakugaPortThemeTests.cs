using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using BMachine.UI.Services;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class SakugaPortThemeTests
{
    [AvaloniaTheory]
    [InlineData(false, "#1F1124", "#2F1428", "#F7C59F", "#7A1F3D")]
    [InlineData(true, "#FBE2CF", "#FFFFFF", "#1F1124", "#7A1F3D")]
    public void TokensMatchAkaneDefaultWithoutInheritingInk(bool light, string background, string paper, string ink, string shadow) // was TokensMatchRustWithoutInheritingInk; palet gambar menggantikan default Rust
    {
        var tokens = ApplicationAppearance.SakugaTokens(light);
        Assert.Equal(Color.Parse(background), ((ISolidColorBrush)tokens["AppBackgroundBrush"]).Color);
        Assert.Equal(Color.Parse(paper), ((ISolidColorBrush)tokens["CardBackgroundBrush"]).Color);
        Assert.Equal(Color.Parse(ink), ((ISolidColorBrush)tokens["TextPrimaryBrush"]).Color);
        Assert.Equal(Color.Parse(light ? "#7A1F3D" : "#E05A47"), ((ISolidColorBrush)tokens["AccentColorBrush"]).Color);
        Assert.Equal(Color.Parse(shadow), ((BoxShadows)tokens["ApplicationSurfaceShadow"])[0].Color);
        Assert.Equal(new CornerRadius(4), tokens["RadiusSm"]);
        Assert.Equal(0, ((BoxShadows)tokens["ApplicationSurfaceShadow"])[0].Blur);
    }

    [AvaloniaTheory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task SharedStylesAreLiveGatedAndPreserveDensityGhostsAndManualOverrides(bool light, bool semi)
    {
        var app = Application.Current!;
        var service = await TestLicensedSakuga.CreateThemeAsync();
        AppearancePaletteService.ClearManual();
        AppearancePaletteService.Select("classic");
        service.SetTheme(light ? BMachine.SDK.ThemeVariantType.Light : BMachine.SDK.ThemeVariantType.Dark);
        await service.SetApplicationStyleAsync("Default", false);
        var action = new Button { Content = "SAVE", Classes = { "Action", "small" } };
        var ghost = new Button { Content = "Close", Classes = { "ghost" } };
        var input = new TextBox();
        var card = new Border { Classes = { "card" } };
        var popup = new Avalonia.Controls.FlyoutPresenter();
        var window = new Window { Content = new StackPanel { Children = { action, ghost, input, card, popup } } };
        StyleInclude? semiStyles = null;
        if (semi)
        {
            semiStyles = new StyleInclude(new Uri("avares://BMachine.UI/"))
            { Source = new Uri("avares://Semi.Avalonia/Themes/Index.axaml") };
            app.Styles.Insert(1, semiStyles);
        }
        window.Styles.Add(new StyleInclude(new Uri("avares://BMachine.UI/"))
        { Source = new Uri("avares://BMachine.UI/Styles/SakugaControls.axaml") });
        // Keep headless font resolution independent of the production Inter bundle.
        window.Resources["FontPrimary"] = FontFamily.Default;
        try
        {
            window.Show();
            var original = (action.BorderThickness, action.FontStyle, card.BoxShadow, input.BorderThickness);
            var height = action.Height;
            var template = action.Template;
            await service.SetApplicationStyleAsync("Sakuga", false);
            SettingsSidebarResizeTests.Flush(window);
            Assert.Equal(new Thickness(2), action.BorderThickness);
            Assert.Equal(FontStyle.Italic, action.FontStyle);
            Assert.Equal(new Thickness(2), input.BorderThickness);
            Assert.True(card.BoxShadow.Count > 0);
            Assert.Contains(action.GetVisualDescendants(), visual =>
                visual is Avalonia.Controls.Presenters.ContentPresenter face && face.BoxShadow.Count > 0
                || visual is Border border && border.BoxShadow.Count > 0);
            Assert.Contains(popup.GetVisualDescendants().OfType<Border>(), border => border.BoxShadow.Count > 0);
            Assert.Equal(new Thickness(2), popup.BorderThickness);
            Assert.Equal(0, ghost.BorderThickness.Left);
            Assert.Equal(height, action.Height);
            Assert.Same(template, action.Template);
            var custom = SolidColorBrush.Parse("#123456");
            AppearancePaletteService.SetManual("AppBackgroundBrush", custom);
            AppearancePaletteService.SetManual("AccentColorBrush", custom);
            AppearancePaletteService.Select("classic");
            Assert.NotSame(custom, app.Resources["AppBackgroundBrush"]);
            Assert.NotSame(custom, app.Resources["AccentColorBrush"]);
            await service.SetApplicationStyleAsync("Default", false);
            SettingsSidebarResizeTests.Flush(window);
            Assert.Equal(original, (action.BorderThickness, action.FontStyle, card.BoxShadow, input.BorderThickness));
            Assert.Same(custom, app.Resources["AccentColorBrush"]);
        }
        finally
        {
            window.Close();
            if (semiStyles is not null) app.Styles.Remove(semiStyles);
            await service.SetApplicationStyleAsync("Default", false);
            AppearancePaletteService.ClearManual();
            AppearancePaletteService.Select("classic");
        }
    }
}
