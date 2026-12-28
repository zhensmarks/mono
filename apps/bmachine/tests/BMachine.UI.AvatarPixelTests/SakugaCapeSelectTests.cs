using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BMachine.UI.RegressionTests;
using BMachine.UI.Services;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.AvatarPixelTests;

public class SakugaCapeSelectTests
{
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CompactSemiMatrixKeepsLabelAndChevronInsideNativeTrigger(bool light)
    {
        await WithTheme(light, async theme =>
        {
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("160,210,260"), RowDefinitions = new RowDefinitions("70,70,70,70,70,70") };
            var combos = new List<ComboBox>();
            int index = 0;
            foreach (var height in new[] { 24d, 32d, 36d })
            foreach (var width in new[] { 110d, 140d })
            foreach (var font in new[] { 11d, 13d, 16d })
            {
                var combo = new ComboBox { Width = width, Height = height, MinHeight = 0, FontSize = font,
                    ItemsSource = new[] { "English", "Indonesia", "Japanese" }, SelectedIndex = 0,
                    VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
                Grid.SetColumn(combo, index % 3); Grid.SetRow(combo, index / 3); grid.Children.Add(combo);
                combos.Add(combo); index++;
            }
            var window = new Window { Width = 650, Height = 460, Content = new Border { Padding = new Thickness(12), Child = grid } };
            try
            {
                window.Show(); Flush(window);
                Save(window, $"matrix-{light}");
                foreach (var combo in combos)
                {
                    Assert.Equal(combo.Height, combo.Bounds.Height);
                    var face = Part<Border>(combo, "Background");
                    var content = Part<ContentPresenter>(combo, "ContentPresenter");
                    var glyph = Part<PathIcon>(combo, "DropDownGlyph");
                    var text = Assert.IsType<TextBlock>(content.Child);
                    var label = new Rect(text.TranslatePoint(default, combo)!.Value, text.Bounds.Size);
                    var icon = new Rect(glyph.TranslatePoint(default, combo)!.Value, glyph.Bounds.Size);
                    Assert.True(label.Left >= 8, $"label inset: {label}");
                    Assert.True(label.Right + 4 <= icon.Left, $"{combo.Height}/{combo.Width}/{combo.FontSize}: {label} overlaps {icon}");
                    Assert.True(label.Top >= 1 && label.Bottom <= combo.Height - 1, $"label vertical: {label}, height {combo.Height}");
                    Assert.True(icon.Right <= combo.Width - 6);
                    Assert.Equal(new CornerRadius(8), face.CornerRadius);
                }
                var native = combos[0];
                var template = native.Template;
                native.IsEnabled = false; Flush(window); Save(window, $"disabled-{light}");
                Assert.False(native.Focus());
                native.IsEnabled = true;
                Assert.True(native.Focus(NavigationMethod.Tab));
                window.KeyPressQwerty(PhysicalKey.F4, RawInputModifiers.None); Flush(window);
                Assert.True(native.IsDropDownOpen);
                var popup = Part<Popup>(native, "PART_Popup");
                Save(popup.Child!, $"popup-{light}");
                window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None); Flush(window);
                Assert.False(native.IsDropDownOpen);
                Assert.Equal(0, native.SelectedIndex);
                window.KeyPressQwerty(PhysicalKey.F4, RawInputModifiers.None);
                window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
                window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None); Flush(window);
                Assert.Equal(1, native.SelectedIndex);
                Assert.False(native.IsDropDownOpen);
                Assert.NotEmpty(native.GetVisualDescendants().OfType<DataValidationErrors>());
                DataValidationErrors.SetError(native, new InvalidOperationException("Synthetic validation")); Flush(window);
                Assert.True(DataValidationErrors.GetHasErrors(native));
                var sakugaError = Assert.IsAssignableFrom<ISolidColorBrush>(Part<Border>(native, "Background").BorderBrush).Color;
                Save(native, $"validation-{light}");
                await theme.SetApplicationStyleAsync("Default", false); Flush(window);
                var nativeError = Assert.IsAssignableFrom<ISolidColorBrush>(Part<Border>(native, "Background").BorderBrush).Color;
                Assert.Equal(nativeError, sakugaError);
                await theme.SetApplicationStyleAsync("Sakuga", false); Flush(window);
                DataValidationErrors.ClearErrors(native); Flush(window);
                Assert.False(DataValidationErrors.GetHasErrors(native));
                await theme.SetApplicationStyleAsync("Default", false); Flush(window);
                Assert.Same(template, native.Template);
                Assert.NotEqual(new CornerRadius(8), Part<Border>(native, "Background").CornerRadius);
                await theme.SetApplicationStyleAsync("Sakuga", false); Flush(window);
                Assert.Equal(new CornerRadius(8), Part<Border>(native, "Background").CornerRadius);
            }
            finally { window.Close(); }
        });
    }

    [AvaloniaTheory]
    [InlineData(false, 600)]
    [InlineData(false, 900)]
    [InlineData(true, 600)]
    [InlineData(true, 900)]
    public async Task ActualSettingsLanguageUsesCapeHeaderWithoutChangingNativeSelection(bool light, int width)
    {
        await WithTheme(light, async theme =>
        {
            var db = new FakeDatabase();
            await db.SetAsync(ApplicationAppearance.SettingKey, "Sakuga");
            var model = new SettingsViewModel(db, () => { }, themeService: theme, allowExternalIntegrations: false);
            await model.InitializationTask;
            theme.SetTheme(light ? BMachine.SDK.ThemeVariantType.Light : BMachine.SDK.ThemeVariantType.Dark);
            model.SelectedMenuIndex = 0;
            var view = new SettingsView { DataContext = model };
            var window = new Window { Width = width, Height = 720, Content = view };
            try
            {
                window.Show(); Flush(window);
                model.IsMobileContentOpen = true; Flush(window);
                var combo = view.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Items.OfType<ComboBoxItem>().Any(i => Equals(i.Content, "English")));
                combo.SelectedIndex = 0; combo.BringIntoView(); Flush(window);
                Assert.True(combo.IsEffectivelyVisible);
                Save(window, $"settings-language-{light}-{width}");
                Save(combo, $"language-trigger-{light}-{width}");
                Assert.Equal(new CornerRadius(8), Part<Border>(combo, "Background").CornerRadius);
                Assert.True(combo.Focus(NavigationMethod.Tab));
                window.KeyPressQwerty(PhysicalKey.F4, RawInputModifiers.None); Flush(window);
                Assert.True(combo.IsDropDownOpen);
                Save(Part<Popup>(combo, "PART_Popup").Child!, $"language-popup-{light}-{width}");
                window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None); Flush(window);
                Assert.Equal(0, combo.SelectedIndex);
                window.KeyPressQwerty(PhysicalKey.F4, RawInputModifiers.None);
                window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
                window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None); Flush(window);
                Assert.Equal(1, combo.SelectedIndex);
                Assert.Equal(1, model.SelectedLanguageIndex);
                Assert.False(combo.IsDropDownOpen);
            }
            finally { window.Close(); }
        });
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CurlIsDecorativeBoundedAndStopsOnCloseReducedMotionThemeOffAndDetach(bool light)
    {
        await WithTheme(light, async theme =>
        {
            var app = Application.Current!;
            app.Resources["SakugaReducedMotion"] = false;
            app.Resources["SakugaMotion"] = "Full";
            var combo = new ComboBox { Width = 140, ItemsSource = new[] { "English", "Indonesia" }, SelectedIndex = 0 };
            var window = new Window { Width = 280, Height = 160, Content = combo };
            try
            {
                window.Show(); Flush(window);
                var layer = AdornerLayer.GetAdornerLayer(combo)!;
                var curl = Assert.Single(layer.Children.OfType<BMachine.UI.Controls.SakugaSelectCurl>());
                Assert.False(curl.IsHitTestVisible); Assert.False(curl.Focusable);
                Assert.False(curl.IsScheduled);
                var faceBounds = Part<Border>(combo, "Background").Bounds;
                combo.IsDropDownOpen = true; Flush(window);
                Assert.True(curl.IsScheduled);
                await Task.Delay(65);
                typeof(BMachine.UI.Controls.SakugaSelectCurl).GetMethod("Tick", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(curl, null);
                Assert.InRange(curl.Progress, .1, .99);
                Save(curl, $"curl-{light}");
                var painted = Raster(curl);
                Assert.Equal(faceBounds, Part<Border>(combo, "Background").Bounds);
                Assert.Equal(0, combo.SelectedIndex);
                combo.IsDropDownOpen = false;
                Assert.False(curl.IsScheduled);
                Assert.NotEqual(painted, Raster(curl));
                combo.IsDropDownOpen = true;
                await Task.Delay(200);
                typeof(BMachine.UI.Controls.SakugaSelectCurl).GetMethod("Tick", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(curl, null);
                Assert.False(curl.IsScheduled);
                combo.IsDropDownOpen = false;
                app.Resources["SakugaReducedMotion"] = true;
                combo.IsDropDownOpen = true; Assert.False(curl.IsScheduled);
                combo.IsDropDownOpen = false;
                app.Resources["SakugaReducedMotion"] = false;
                combo.IsDropDownOpen = true; Assert.True(curl.IsScheduled);
                await theme.SetApplicationStyleAsync("Default", false); Flush(window);
                Assert.False(curl.IsScheduled);
                Assert.Empty(layer.Children.OfType<BMachine.UI.Controls.SakugaSelectCurl>());
                await theme.SetApplicationStyleAsync("Sakuga", false); Flush(window);
                combo.IsDropDownOpen = false;
                combo.IsDropDownOpen = true;
                curl = Assert.Single(layer.Children.OfType<BMachine.UI.Controls.SakugaSelectCurl>());
                Assert.True(curl.IsScheduled);
                window.Close();
                Assert.False(curl.IsScheduled);
            }
            finally { window.Close(); }
        });
    }

    private static async Task WithTheme(bool light, Func<ThemeService, Task> action)
    {
        Assert.Contains("cape-select", Environment.GetEnvironmentVariable("BMACHINE_APPDATA_ROOT")!);
        var app = Application.Current!;
        var semi = new StyleInclude(new Uri("avares://Semi.Avalonia/")) { Source = new Uri("avares://Semi.Avalonia/Themes/Index.axaml") };
        var faces = new StyleInclude(new Uri("avares://BMachine.UI/")) { Source = new Uri("avares://BMachine.UI/Styles/SakugaControls.axaml") };
        var oldFont = app.Resources["FontPrimary"];
        app.Resources["FontPrimary"] = new FontFamily("avares://BMachine.UI/Assets/Fonts#Inter");
        app.Styles.Add(semi); app.Styles.Add(faces);
        var theme = await TestLicensedSakuga.CreateThemeAsync();
        theme.SetTheme(light ? BMachine.SDK.ThemeVariantType.Light : BMachine.SDK.ThemeVariantType.Dark);
        await theme.SetApplicationStyleAsync("Sakuga", false);
        app.Resources["SakugaReducedMotion"] = true;
        try { await action(theme); }
        finally
        {
            await theme.SetApplicationStyleAsync("Default", false);
            app.Resources["FontPrimary"] = oldFont;
            app.Resources["SakugaReducedMotion"] = false;
            app.Styles.Remove(faces); app.Styles.Remove(semi);
        }
    }
    private static T Part<T>(Control owner, string name) where T : Control => owner.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
    private static void Flush(Window window) { Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); Dispatcher.UIThread.RunJobs(); }
    private static byte[] Raster(Control control)
    {
        using var image = new RenderTargetBitmap(PixelSize.FromSize(control.Bounds.Size, 1));
        image.Render(control);
        using var stream = new MemoryStream(); image.Save(stream); return stream.ToArray();
    }
    private static void Save(Control control, string name)
    {
        if (Environment.GetEnvironmentVariable("BMACHINE_POLISH_SHOTS") is not { } dir) return;
        Directory.CreateDirectory(dir);
        using var image = new RenderTargetBitmap(PixelSize.FromSize(control.Bounds.Size, 1));
        image.Render(control); image.Save(Path.Combine(dir, name + ".png"));
    }
}
