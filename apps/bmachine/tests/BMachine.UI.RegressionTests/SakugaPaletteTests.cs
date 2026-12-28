using Avalonia;

using Avalonia.Controls;

using Avalonia.Headless.XUnit;

using Avalonia.Media;

using BMachine.SDK;

using BMachine.UI.Services;

using BMachine.UI.Views;

using BMachine.UI.ViewModels;

using Xunit;

namespace BMachine.UI.RegressionTests;

public sealed class SakugaPaletteTests

{

    private static Color Brush(string key) => ((ISolidColorBrush)Application.Current!.Resources[key]!).Color;

    [AvaloniaFact]

    public async Task AppearanceSelectorsPersistIndependentModesAndRestoreOrdinaryChoices()

    {

        var db = new FakeDatabase();

        await db.SetAsync(AppearancePaletteService.SettingKey, "gwen");

        await db.SetAsync("Settings.Accent", "#6789AB");

        await db.SetAsync("Appearance.Background.Dark", "#193241");

        await db.SetAsync("Settings.Color.Late", "#554466");

        var theme = await TestLicensedSakuga.CreateThemeAsync(db);

        try

        {

            await theme.InitializeAsync();

            var vm = new SettingsViewModel(db, () => { }, themeService: theme);

            await vm.InitializationTask;

            var view = new SettingsView { DataContext = vm };

            vm.SelectedMenuIndex = 1;

            var darkCombo = view.FindControl<ComboBox>("SakugaDarkPaletteCombo")!;

            var ordinaryCombo = view.FindControl<ComboBox>("AppearancePaletteComboBox")!;

            Assert.False(darkCombo.IsEffectivelyVisible);

            view.FindControl<ComboBox>("ApplicationStyleComboBox")!.SelectedItem = "Sakuga";
            vm.SaveAppearancePreferencesCommand.Execute(null);
            await vm.AppearanceSaveTask;

            Assert.True(vm.UsesSakugaPalette);

            Assert.True(darkCombo.IsEffectivelyVisible);

            Assert.False(ordinaryCombo.IsEffectivelyVisible);

            darkCombo.SelectedItem = "Asagi · Shallow sea";

            await vm.SakugaPaletteChangeTask;

            view.FindControl<ComboBox>("SakugaLightPaletteCombo")!.SelectedItem = "Kogane · Liquid gold";

            await vm.SakugaPaletteChangeTask;

            Assert.Equal("Asagi · Shallow sea", await db.GetAsync<string>(ApplicationAppearance.SakugaPaletteDarkKey));

            Assert.Equal("Kogane · Liquid gold", await db.GetAsync<string>(ApplicationAppearance.SakugaPaletteLightKey));

            var restart = new ThemeService(db, new SakugaEntitlementService(db, () => TestLicensedSakuga.MachineId));

            await restart.InitializeAsync();

            Assert.Equal(Color.Parse("#0B1D2E"), Brush("AppBackgroundBrush"));

            restart.SetTheme(ThemeVariantType.Light);

            Assert.Equal(Color.Parse("#FDF8E2"), Brush("AppBackgroundBrush"));

            restart.SetTheme(ThemeVariantType.Dark);

            await restart.SetApplicationStyleAsync("Ink");

            Assert.Equal(Color.Parse("#193241"), Brush("AppBackgroundBrush"));

            Assert.Equal(Color.Parse("#6789AB"), Brush("AccentColorBrush"));

            Assert.Equal(Color.Parse("#554466"), Brush("AccentLateBrush"));

            Assert.Equal("gwen", await db.GetAsync<string>(AppearancePaletteService.SettingKey));

            await restart.SetSakugaPaletteAsync(false, "Kogane · Liquid gold");

            Assert.Equal("Asagi · Shallow sea", await db.GetAsync<string>(ApplicationAppearance.SakugaPaletteDarkKey));

            Assert.Equal(Color.Parse("#193241"), Brush("AppBackgroundBrush"));

        }

        finally { await theme.SetApplicationStyleAsync("Default", false); AppearancePaletteService.ClearManual(); AppearancePaletteService.Select("classic"); }

    }

    [AvaloniaFact]

    public async Task StoredPaletteCannotActivateLockedStyle()

    {

        var db = new FakeDatabase();

        await db.SetAsync(ApplicationAppearance.SettingKey, "Sakuga");

        await db.SetAsync(ApplicationAppearance.SakugaPaletteDarkKey, "Asagi · Shallow sea");

        var theme = new ThemeService(db);

        await theme.InitializeAsync();

        Assert.Equal("Default", theme.ApplicationStyle);

        Assert.Equal(false, Application.Current!.Resources["SakugaEnabled"]);

        await theme.SetSakugaPaletteAsync(false, "Kogane · Liquid gold");

        Assert.Equal("Asagi · Shallow sea", await db.GetAsync<string>(ApplicationAppearance.SakugaPaletteDarkKey));

        AppearancePaletteService.ClearManual();

    }

    [AvaloniaFact]

    public void FreshSakugaStateDefaultsToAkaneNotLegacyViolet()

    {

        var stateType = typeof(AppearancePaletteService).GetNestedType("State", System.Reflection.BindingFlags.NonPublic)!;

        var state = Activator.CreateInstance(stateType)!;

        Assert.Equal("Akane · Madder sky", stateType.GetField("DarkSakuga")!.GetValue(state));

        Assert.Equal("Akane · Madder sky", stateType.GetField("LightSakuga")!.GetValue(state));

        Assert.Equal("Akane · Madder sky", ApplicationAppearance.NormalizePalette(null));

    }

    [AvaloniaFact]

    public void FiveImagePalettesExposeExactSwatchesAndLegacyChoicesNormalize()

    {

        var expected = new[]

        {

("Akane · Madder sky", "#1F1124", "#7A1F3D", "#E05A47", "#F7C59F", 35, 68),

("Asagi · Shallow sea", "#0B1D2E", "#1B5E7A", "#5FB3B3", "#DDF2EE", 38, 72),

("Kogane · Liquid gold", "#221810", "#6B4423", "#D48C2E", "#FBF0C4", 34, 66),

("Sumire · Wild violet", "#141326", "#443C78", "#8E7DBE", "#ECE6F6", 40, 70),

("Koke · Sunlit moss", "#0F1A14", "#2F5233", "#7CA94D", "#EAF4C6", 36, 68),

("Violet · Original Sakuga", "#0E0E13", "#16161C", "#7C3AED", "#FDFDFB", 35, 68)

};

        Assert.Equal(expected.Select(x => x.Item1), ApplicationAppearance.SakugaPalettes);
        Assert.Contains("Akane · Madder sky", ApplicationAppearance.SakugaPalettes);
        Assert.Contains("Violet · Original Sakuga", ApplicationAppearance.SakugaPalettes);

        Assert.Equal("Akane · Madder sky", ApplicationAppearance.NormalizePalette(null));

        Assert.Equal("Asagi · Shallow sea", ApplicationAppearance.NormalizePalette("Tide"));

        Assert.Equal("Kogane · Liquid gold", ApplicationAppearance.NormalizePalette("Ember"));

        Assert.Equal("Violet · Original Sakuga", ApplicationAppearance.NormalizePalette("Violet"));

        foreach (var (name, dark, shade, accent, light, shadeStop, accentStop) in expected)

        {

            var darkTokens = ApplicationAppearance.SakugaTokens(false, name);

            var lightTokens = ApplicationAppearance.SakugaTokens(true, name);

            Color Read(IReadOnlyDictionary<string, object> tokens, string key) => tokens[key] switch

            {

                ISolidColorBrush brush => brush.Color,

                Color color => color,

                _ => throw new Xunit.Sdk.XunitException($"Unexpected token type for {key}")

            };

            Assert.Equal(Color.Parse(dark), Read(darkTokens, "AppBackgroundBrush"));

            Assert.Equal(Color.Parse(shade), Read(darkTokens, "SakugaShadowBrush"));

            Assert.Equal(Color.Parse(accent), Read(darkTokens, "AccentColorBrush"));

            Assert.Equal(Color.Parse(light), Read(darkTokens, "TextPrimaryBrush"));
            Assert.Equal(Color.Parse(dark), Read(darkTokens, "SakugaPaletteBaseBrush"));
            Assert.Equal(Color.Parse(shade), Read(darkTokens, "SakugaPaletteShadeBrush"));
            Assert.Equal(Color.Parse(accent), Read(darkTokens, "SakugaPaletteAccentBrush"));
            Assert.Equal(Color.Parse(light), Read(darkTokens, "SakugaPaletteHighlightBrush"));
            var gradient = (LinearGradientBrush)darkTokens["SakugaPaletteGradientBrush"];
            Assert.Equal(4, gradient.GradientStops.Count);
            Assert.Equal(0d, gradient.GradientStops[0].Offset);
            Assert.Equal(shadeStop / 100d, gradient.GradientStops[1].Offset);
            Assert.Equal(accentStop / 100d, gradient.GradientStops[2].Offset);
            Assert.Equal(1d, gradient.GradientStops[3].Offset);
            Assert.Equal(Color.Parse(dark), gradient.GradientStops[0].Color);
            Assert.Equal(Color.Parse(shade), gradient.GradientStops[1].Color);
            Assert.Equal(Color.Parse(accent), gradient.GradientStops[2].Color);
            Assert.Equal(Color.Parse(light), gradient.GradientStops[3].Color);

            Assert.Equal(Color.Parse(dark), Read(lightTokens, "TextPrimaryBrush"));
            Assert.Equal(Color.Parse(shade), Read(lightTokens, "AccentColorBrush"));
            Assert.Equal(Color.Parse(light), Read(lightTokens, "SakugaPaletteHighlightBrush"));
            var lightBackground = ((ISolidColorBrush)lightTokens["AppBackgroundBrush"]).Color;
            var mixed = Color.FromRgb(
                (byte)Math.Round(255 + (Color.Parse(light).R - 255) * .5),
                (byte)Math.Round(255 + (Color.Parse(light).G - 255) * .5),
                (byte)Math.Round(255 + (Color.Parse(light).B - 255) * .5));
            Assert.Equal(mixed, lightBackground);

        }

    }

    [AvaloniaTheory]

    [InlineData(true)]

    [InlineData(false)]

    public void EachChoiceHasReadableTextButtonsAndDistinctStatusColors(bool light)

    {

        foreach (var name in ApplicationAppearance.SakugaPalettes)

        {

            var tokens = ApplicationAppearance.SakugaTokens(light, name);

            Color Read(string key) => ((ISolidColorBrush)tokens[key]).Color;

            var roles = new[] { "Editing", "Revision", "Late", "Points" }.Select(role => Read($"Accent{role}Brush")).ToArray();

            Assert.Equal(4, roles.Distinct().Count());

            foreach (var surface in new[] { "AppBackgroundBrush", "CardBackgroundBrush", "BgHoverBrush" })
            {
                Assert.True(AppearancePaletteService.Contrast(Read("TextPrimaryBrush"), Read(surface)) >= 7, $"{name} {light} primary text on {surface}");
                Assert.True(AppearancePaletteService.Contrast(Read("TextSecondaryBrush"), Read(surface)) >= 4.5, $"{name} {light} secondary text on {surface}");
            }
            foreach (var button in new[] { "ButtonPrimaryBackgroundBrush", "ButtonPrimaryHoverBrush", "ButtonPrimaryPressedBrush" })
                Assert.True(AppearancePaletteService.Contrast(Read(button), Read("ButtonPrimaryForegroundBrush")) >= 4.5, $"{name} {light} {button}");

        }

    }

}

