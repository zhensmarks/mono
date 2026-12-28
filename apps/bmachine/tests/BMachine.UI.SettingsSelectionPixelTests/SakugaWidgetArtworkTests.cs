using System.Runtime.CompilerServices;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BMachine.Core.Database;
using BMachine.UI.Controls;
using BMachine.UI.RegressionTests;
using BMachine.UI.Services;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using CommunityToolkit.Mvvm.Input;
using Xunit;

namespace BMachine.UI.CompactPixelTests;

public class SakugaWidgetArtworkTests
{
    private const string Setting = "Settings.Appearance.Sakuga.WidgetArtwork";
    private const string Resource = "SakugaWidgetArtwork";

    private static void Flush(Window window)
    {
        Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); Dispatcher.UIThread.RunJobs();
    }

    private static void Tap(Window window, PhysicalKey key)
    {
        window.KeyPressQwerty(key, RawInputModifiers.None);
        window.KeyReleaseQwerty(key, RawInputModifiers.None);
        Flush(window);
    }

    private static byte[] Raster(Control control)
    {
        using var bitmap = new RenderTargetBitmap(new PixelSize((int)Math.Ceiling(control.Bounds.Width), (int)Math.Ceiling(control.Bounds.Height)));
        bitmap.Render(control);
        using var png = new MemoryStream(); bitmap.Save(png); return png.ToArray();
    }

    private static StyleInclude Include(string uri) => new(new Uri("avares://BMachine.UI/")) { Source = new Uri(uri) };

    [AvaloniaTheory]
    [InlineData(false, 900)]
    [InlineData(true, 500)]
    public async Task CompiledPickerChangesDashboardAndPersistsOnlySakugaArtwork(bool light, int width)
    {
        var root = Path.Combine(Environment.GetEnvironmentVariable("BMACHINE_SETTINGS_TEST_ROOT")!, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var previousRoot = Environment.GetEnvironmentVariable("BMACHINE_APPDATA_ROOT");
        Environment.SetEnvironmentVariable("BMACHINE_APPDATA_ROOT", root);
        var app = Application.Current!;
        var fluent = app.Styles.OfType<Avalonia.Themes.Fluent.FluentTheme>().Single();
        var semi = Include("avares://Semi.Avalonia/Themes/Index.axaml");
        var faces = Include("avares://BMachine.UI/Styles/SakugaControls.axaml");
        var nav = Include("avares://BMachine.UI/Styles/TrelloNavigation.axaml");
        app.Styles.Remove(fluent); app.Styles.Insert(0, semi); app.Styles.Add(nav); app.Styles.Add(faces);
        var oldFont = app.Resources["FontPrimary"];
        var oldDensity = new[] { "DensityBtnHeight", "DensityBtnFont", "DensityBtnPadding", "DensityIconBtn", "DensityIcon", "DensityIconStroke", "DensityTextBody", "DensityTextCaption" }
            .ToDictionary(key => key, key => app.Resources.TryGetValue(key, out var value) ? value : null);
        app.Resources["FontPrimary"] = new FontFamily("avares://BMachine.UI/Assets/Fonts#Inter");
        var path = Path.Combine(root, "settings.db");
        var db = new DatabaseService(path);
        var theme = await TestLicensedSakuga.CreateThemeAsync(db);
        await db.SetAsync(ApplicationAppearance.SettingKey, "Sakuga");
        await db.SetAsync("Settings.Theme", light ? "Light" : "Dark");
        await db.SetAsync(ApplicationAppearance.SakugaPaletteLightKey, "Tide");
        await db.SetAsync(ApplicationAppearance.SakugaPaletteDarkKey, "Ember");
        await db.SetAsync("Settings.Appearance.Sakuga.Motion", "Off");
        await db.SetAsync("Settings.Appearance.Sakuga.ReducedMotion", "True");
        var language = new LanguageService(db); await language.InitializeAsync();
        await theme.InitializeAsync();
        var settings = new SettingsViewModel(db, () => {}, languageService: language, themeService: theme, allowExternalIntegrations: false) { SelectedMenuIndex = 1 };
        await settings.InitializationTask;
        var view = new SettingsView { DataContext = settings };
        var window = new Window { Width = 900, Height = 780, Content = view };
        var model = (DashboardViewModel)RuntimeHelpers.GetUninitializedObject(typeof(DashboardViewModel));
        typeof(DashboardViewModel).GetField("_languageService", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.SetValue(model, language);
        model.LogItems = new(); model.BatchVM = new BatchViewModel(null, null);
        model.IsDashboardTabSelected = true; model.StatEditing = "42"; model.StatRevision = "18"; model.StatLate = "7"; model.StatPoints = "256";
        var dashboard = new DashboardView { DataContext = model };
        var dashWindow = new Window { Width = width == 500 ? 385 : 690, Height = 400, Content = dashboard };
        try
        {
            dashWindow.Show(); Flush(dashWindow); window.Show(); Flush(window);
            window.Width = width; Flush(window); settings.IsMobileContentOpen = true; Flush(window);
            var picker = Assert.IsType<ComboBox>(view.FindControl<ComboBox>("SakugaWidgetArtworkPicker"));
            var preview = Assert.IsType<StatWidget>(view.FindControl<StatWidget>("SakugaWidgetArtworkPreview"));
            var stats = dashboard.FindControl<Grid>("Part_Stats")!;
            var widgets = stats.Children.OfType<StatWidget>().ToArray();
            Assert.Equal(4, widgets.Length);
            Assert.True(picker.IsEffectivelyVisible);
            Assert.Equal(6, picker.ItemCount);
            Assert.Equal(0, picker.SelectedIndex);
            foreach (var widget in widgets)
            {
                var border = widget.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PART_Border");
                border.Transitions = null;
                Assert.NotEmpty(widget.Label);
            }
            var baseline = widgets.Select(w => w.FindControl<TextBlock>("PART_BarValue")!.Bounds).ToArray();
            var rasters = new List<byte[]>();
            var previews = new List<byte[]>();
            for (var i = 0; i < picker.ItemCount; i++)
            {
                picker.BringIntoView(); Flush(window);
                Assert.True(picker.Focus(NavigationMethod.Tab));
                Tap(window, PhysicalKey.F4); Assert.True(picker.IsDropDownOpen);
                Tap(window, PhysicalKey.Home);
                for (var step = 0; step < i; step++) Tap(window, PhysicalKey.ArrowDown);
                Tap(window, PhysicalKey.Enter);
                Assert.False(picker.IsDropDownOpen);
                Assert.Equal(i, picker.SelectedIndex);
                Flush(dashWindow);
                var pixels = Raster(stats);
                Assert.DoesNotContain(rasters, previous => previous.SequenceEqual(pixels));
                rasters.Add(pixels);
                Assert.All(widgets.Append(preview), widget =>
                {
                    var art = Assert.Single(widget.GetVisualDescendants().OfType<SakugaWidgetBackdrop>());
                    Assert.True(art.IsEffectivelyVisible); Assert.False(art.IsHitTestVisible);
                });
                Assert.Equal(baseline, widgets.Select(w => w.FindControl<TextBlock>("PART_BarValue")!.Bounds));
                var previewPixels = Raster(preview);
                Assert.DoesNotContain(previews, previous => previous.SequenceEqual(previewPixels));
                previews.Add(previewPixels);
                var evidence = Environment.GetEnvironmentVariable("BMACHINE_SETTINGS_EVIDENCE")!;
                Directory.CreateDirectory(evidence);
                File.WriteAllBytes(Path.Combine(evidence, $"artwork-{light}-{i}.png"), pixels);
                File.WriteAllBytes(Path.Combine(evidence, $"artwork-preview-{light}-{i}.png"), previewPixels);
                if (i == 1) File.WriteAllBytes(Path.Combine(evidence, $"artwork-settings-{light}.png"), Raster(window));
            }
            await settings.SakugaWidgetArtworkChangeTask;
            string? stored = await db.GetAsync<string>(Setting);
            Assert.Equal(SakugaWidgetArtwork.Minimal, stored);
            var reopened = new DatabaseService(path);
            var fresh = new ThemeService(reopened, new SakugaEntitlementService(reopened, () => TestLicensedSakuga.MachineId));
            await fresh.InitializeAsync();
            Assert.Equal(stored, app.Resources[Resource]);
            var settingsAgain = new SettingsViewModel(reopened, () => {}, languageService: language, themeService: fresh, allowExternalIntegrations: false);
            await settingsAgain.InitializationTask;
            view.DataContext = settingsAgain; settingsAgain.SelectedMenuIndex = 1; settingsAgain.IsMobileContentOpen = true; Flush(window);
            Assert.Equal(5, picker.SelectedIndex);
            foreach (var ordinary in new[] { "Default", "Ink" })
            {
                settingsAgain.AppearanceDraftApplicationStyle = ordinary;
                settingsAgain.SaveAppearancePreferencesCommand.Execute(null);
                await settingsAgain.AppearanceSaveTask; Flush(window); Flush(dashWindow);
                Assert.False(picker.IsEffectivelyVisible);
                Assert.All(widgets, widget => Assert.False(widget.GetVisualDescendants().OfType<SakugaWidgetBackdrop>().Single().IsEffectivelyVisible));
                var stable = Raster(stats);
                app.Resources[Resource] = ordinary == "Default" ? SakugaWidgetArtwork.Katakana : SakugaWidgetArtwork.SpeedLines;
                Flush(dashWindow);
                Assert.Equal(stable, Raster(stats));
                Assert.Equal(stored, await reopened.GetAsync<string>(Setting));
            }
            await reopened.SetAsync(Setting, "unknown future artwork");
            await fresh.SetApplicationStyleAsync("Sakuga"); Flush(dashWindow);
            Assert.Equal(rasters[0], Raster(stats));
            Assert.Equal("unknown future artwork", await reopened.GetAsync<string>(Setting));

            var opens = 0;
            var popouts = 0;
            var editing = widgets[0];
            editing.Command = new RelayCommand(() => opens++);
            editing.WindowCommand = new RelayCommand(() => popouts++);
            var button = editing.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("StatBtn"));
            var popout = editing.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("statWindowBtn"));
            foreach (var (density, artwork) in Enum.GetValues<UiDensity>().Zip(SakugaWidgetArtwork.Choices.Skip(1)))
            {
                UiDensityService.Apply(density);
                await fresh.SetSakugaWidgetArtworkAsync(artwork.Id);
                Flush(dashWindow);
                foreach (var widget in widgets)
                {
                    var label = widget.FindControl<TextBlock>("StatLabel")!;
                    Assert.Equal(widget.Label, label.Text);
                    Assert.False(Assert.Single(label.TextLayout.TextLines).HasCollapsed,
                        $"{widget.Label} must fit the header on the {widget.Bounds.Width}-DIP widget.");
                    var typeface = new Typeface(label.FontFamily, label.FontStyle, label.FontWeight, label.FontStretch);
                    var naturalWidth = new FormattedText(widget.Label, CultureInfo.InvariantCulture,
                        label.FlowDirection, typeface, label.FontSize, label.Foreground).Width + (widget.Label.Length - 1) * label.LetterSpacing;
                    Assert.True(naturalWidth <= label.Bounds.Width, $"Full {widget.Label} needs {naturalWidth:F1} DIP; header gives {label.Bounds.Width:F1}.");
                    var arrow = widget.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("statWindowBtn"));
                    var textPoint = label.TranslatePoint(default, widget)!.Value;
                    var arrowPoint = arrow.TranslatePoint(default, widget)!.Value;
                    Assert.True(arrowPoint.X - textPoint.X - naturalWidth >= 5);
                    var value = widget.FindControl<TextBlock>("PART_BarValue")!;
                    var suffix = widget.FindControl<TextBlock>("PART_BarSuffix")!;
                    Assert.Equal(widget.Value, value.Text); Assert.Equal(widget.Suffix, suffix.Text);
                    Assert.InRange(value.FontSize, 16, 72); Assert.InRange(label.FontSize, 11, 16);
                    var valueOrigin = value.TranslatePoint(default, widget)!.Value;
                    var suffixOrigin = suffix.TranslatePoint(default, widget)!.Value;
                    Assert.True(valueOrigin.X + value.Bounds.Width < suffixOrigin.X);
                    Assert.True(suffixOrigin.X + suffix.Bounds.Width < widget.Bounds.Width - 2);
                }
                foreach (var target in new[] { button, popout })
                {
                    var center = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), dashWindow)!.Value;
                    dashWindow.MouseMove(center); dashWindow.MouseDown(center, MouseButton.Left); dashWindow.MouseUp(center, MouseButton.Left);
                }
                Assert.True(button.Focus(NavigationMethod.Tab)); Tap(dashWindow, PhysicalKey.Space);
            }
            Assert.Equal(6, opens); Assert.Equal(3, popouts);

            var locked = new ThemeService(reopened, new SakugaEntitlementService(reopened, () => "different-synthetic-pc"));
            await locked.SetApplicationStyleAsync("Sakuga", false); Flush(dashWindow);
            Assert.False(app.Resources["SakugaEnabled"] is true);
            var beforeDeniedChoice = await reopened.GetAsync<string>(Setting);
            await locked.SetSakugaWidgetArtworkAsync(SakugaWidgetArtwork.Minimal);
            Assert.Equal(beforeDeniedChoice, await reopened.GetAsync<string>(Setting));
        }
        finally
        {
            window.Close(); dashWindow.Close(); await theme.SetApplicationStyleAsync("Default", false);
            app.Resources.Remove(Resource); app.Resources["FontPrimary"] = oldFont;
            foreach (var (key, value) in oldDensity)
                if (value is null) app.Resources.Remove(key); else app.Resources[key] = value;
            app.Resources["SakugaReducedMotion"] = false; app.Resources["SakugaMotion"] = "Lite";
            app.Styles.Remove(faces); app.Styles.Remove(nav); app.Styles.Remove(semi); app.Styles.Insert(0, fluent);
            Environment.SetEnvironmentVariable("BMACHINE_APPDATA_ROOT", previousRoot);
        }
    }
}
