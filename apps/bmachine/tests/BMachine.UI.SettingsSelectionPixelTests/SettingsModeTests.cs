using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BMachine.UI.RegressionTests;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.CompactPixelTests;

public sealed class SettingsModeTests
{
    private static void Flush(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static byte[] Raster(Control control)
    {
        using var bitmap = new RenderTargetBitmap(new PixelSize(
            (int)Math.Ceiling(control.Bounds.Width), (int)Math.Ceiling(control.Bounds.Height)));
        bitmap.Render(control);
        using var stream = new MemoryStream();
        bitmap.Save(stream);
        return stream.ToArray();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AppearanceCardsAreGlanceableAndThemeDraftWaitsForSave(bool light)
    {
        var previousRoot = Environment.GetEnvironmentVariable("BMACHINE_APPDATA_ROOT");
        var root = Path.Combine(Environment.GetEnvironmentVariable("BMACHINE_SETTINGS_TEST_ROOT")!, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        Environment.SetEnvironmentVariable("BMACHINE_APPDATA_ROOT", root);
        var app = Application.Current!;
        var database = new FakeDatabase();
        await database.SetAsync("Settings.Theme", light ? "Light" : "Dark");
        await database.SetAsync("Settings.Appearance.ApplicationStyle", "Sakuga");
        var theme = await TestLicensedSakuga.CreateThemeAsync(database);
        await theme.SetThemeAsync(light ? BMachine.SDK.ThemeVariantType.Light : BMachine.SDK.ThemeVariantType.Dark);
        var language = new BMachine.UI.Services.LanguageService(database);
        await language.InitializeAsync();
        var vm = new SettingsViewModel(database, () => { }, languageService: language,
            themeService: theme, allowExternalIntegrations: false);
        await vm.InitializationTask;
        vm.SelectedMenuIndex = 1;
        vm.BeginAppearanceDraft();
        var view = new SettingsView { DataContext = vm };
        var window = new Window { Content = view, Width = 900, Height = 760 };
        var evidence = Environment.GetEnvironmentVariable("BMACHINE_SETTINGS_EVIDENCE")!;
        Directory.CreateDirectory(evidence);
        try
        {
            window.Show();
            Flush(window);
            var auto = view.FindControl<Button>("Part_AppearanceThemeAuto")!;
            var lightCard = view.FindControl<Button>("Part_AppearanceThemeLight")!;
            var dark = view.FindControl<Button>("Part_AppearanceThemeDark")!;
            var save = view.FindControl<Button>("Part_AppearanceSave")!;
            Assert.True(vm.IsAppearanceReducedMotionAvailable);
            var swatches = view.GetVisualDescendants().OfType<Button>().Where(button => button.Classes.Contains("appearanceSwatch")).ToArray();
            Assert.Equal(5, swatches.Length);
            Assert.Single(swatches.Where(button => button.Classes.Contains("active")));

            foreach (var width in new[] { 900, 500, 360 })
            {
                window.Width = width;
                Flush(window);
                vm.IsMobileContentOpen = true;
                Flush(window);
                var cards = new[] { auto, lightCard, dark };
                foreach (var card in cards)
                {
                    Assert.True(card.IsEffectivelyVisible);
                    var contentWidth = view.FindControl<Grid>("Part_ContentWrapper")!.Bounds.Width;
                    Assert.True(card.Bounds.Width > 70, $"card width={card.Bounds.Width} at window={width}; content width={contentWidth}");
                    Assert.True(card.Bounds.Height >= 80, $"card height={card.Bounds.Height}");
                }
                var content = view.FindControl<Grid>("Part_ContentWrapper")!;
                foreach (var card in cards)
                {
                    var point = card.TranslatePoint(default, content)!.Value;
                    Assert.True(point.X >= -0.5 && point.X + card.Bounds.Width <= content.Bounds.Width + 0.5,
                        $"theme card outside content: {point} {card.Bounds} content={content.Bounds} width={width}");
                }
                File.WriteAllBytes(Path.Combine(evidence, $"appearance-cards-{light}-{width}.png"), Raster(window));
            }

            Assert.Equal(light ? Avalonia.Styling.ThemeVariant.Light : Avalonia.Styling.ThemeVariant.Dark, app.RequestedThemeVariant);
            vm.SelectAppearanceThemeCommand.Execute("2");
            Flush(window);
            Assert.True(auto.Classes.Contains("active"));
            Assert.Equal(light ? Avalonia.Styling.ThemeVariant.Light : Avalonia.Styling.ThemeVariant.Dark, app.RequestedThemeVariant);
            Assert.True(save.IsEnabled);
            vm.SaveAppearancePreferencesCommand.Execute(null);
            await vm.AppearanceSaveTask;
            Assert.Equal("System", await database.GetAsync<string>("Settings.Theme"));
            Assert.Equal(Avalonia.Styling.ThemeVariant.Default, app.RequestedThemeVariant);
            Assert.False(vm.IsAppearanceDraftDirty);

            await theme.SetApplicationStyleAsync("Default", false);
            vm.AppearanceDraftApplicationStyle = "Default";
            Flush(window);
            Assert.False(vm.IsAppearanceReducedMotionAvailable);
            Assert.False(view.FindControl<ToggleButton>("Part_AppearanceReducedMotion")!.IsEnabled);
        }
        finally
        {
            window.Close();
            await theme.SetApplicationStyleAsync("Default", false);
            Environment.SetEnvironmentVariable("BMACHINE_APPDATA_ROOT", previousRoot);
        }
    }
}
