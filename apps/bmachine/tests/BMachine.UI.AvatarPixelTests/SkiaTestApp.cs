using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Themes.Fluent;

[assembly: AvaloniaTestApplication(typeof(BMachine.UI.AvatarPixelTests.SkiaTestApp))]

namespace BMachine.UI.AvatarPixelTests;

/// <summary>
/// Real Skia-backed headless app dedicated to pixel/screenshot checks of the Dashboard
/// profile avatar. Kept in its own test project so the main regression suite keeps its
/// original headless-drawing text metrics.
/// </summary>
public class SkiaTestApp : Application
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<SkiaTestApp>()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .UseSkia();

    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        Styles.Add(new StyleInclude(new Uri("avares://BMachine.UI/"))
        {
            Source = new Uri("avares://Avalonia.Controls.DataGrid/Themes/Fluent.xaml")
        });
        Styles.Add(new StyleInclude(new Uri("avares://BMachine.UI/"))
        {
            Source = new Uri("avares://BMachine.UI/Styles/BMachineDesignSystem.axaml")
        });

        Resources.MergedDictionaries.Add(new ResourceInclude(new Uri("avares://BMachine.UI/"))
        {
            Source = new Uri("avares://BMachine.UI/Themes/DarkTheme.axaml")
        });
        Resources.MergedDictionaries.Add(new ResourceInclude(new Uri("avares://BMachine.UI/"))
        {
            Source = new Uri("avares://BMachine.UI/Styles/TablerIcons.axaml")
        });

        Resources["FontPrimary"] = new FontFamily("Noto Sans");
        Resources["FontMono"] = new FontFamily("Noto Sans Mono");
    }
}
