using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Presenters;
using Avalonia.Headless.XUnit;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BMachine.UI.RegressionTests;
using Xunit;

namespace BMachine.UI.AvatarPixelTests;

public class SakugaCompactTextPixelTests
{
    [AvaloniaTheory]
    [InlineData("Default")] [InlineData("Ink")]
    public async Task InactiveStyleAddsNoLayoutOrPixelChanges(string applicationStyle)
    {
        var app = Application.Current!;
        var theme = await TestLicensedSakuga.CreateThemeAsync();
        await theme.SetApplicationStyleAsync(applicationStyle, false);
        app.Resources["SakugaReducedMotion"] = true;
        var panel = new StackPanel { Spacing = 8, Margin = new Thickness(12) };
        panel.Children.Add(new Button { Content = "Simpan pengaturan pekerjaan", Classes = { "primary" }, Height = 28 });
        panel.Children.Add(new TextBox { Text = "Pengaturan pekerjaan tersimpan", Height = 28, MinHeight = 0 });
        panel.Children.Add(new ComboBox { ItemsSource = new[] { "Pilihan pekerjaan" }, SelectedIndex = 0, Height = 28, MinHeight = 0 });
        panel.Children.Add(new CheckBox { Content = "Aktifkan pekerjaan" });
        panel.Children.Add(new ToggleButton { Classes = { "Switch" }, Width = 44, Height = 24 });
        var styles = new StyleInclude(new Uri("avares://BMachine.UI/")) { Source = new Uri("avares://BMachine.UI/Styles/SakugaControls.axaml") };
        var window = new Window { Width = 360, Height = 300, Content = panel };
        try
        {
            window.Show(); Flush(window);
            foreach (var control in window.GetVisualDescendants().OfType<Control>()) control.Transitions = new Avalonia.Animation.Transitions();
            Flush(window);
            var bounds = panel.Children.Select(c => c.Bounds).ToArray();
            var before = Raster(window);
            app.Styles.Add(styles); Flush(window);
            Assert.Equal(bounds, panel.Children.Select(c => c.Bounds).ToArray());
            Assert.Equal(before, Raster(window));
            await theme.SetApplicationStyleAsync("Sakuga", false); Flush(window);
            await theme.SetApplicationStyleAsync(applicationStyle, false); Flush(window);
            Assert.Equal(bounds, panel.Children.Select(c => c.Bounds).ToArray());
            Assert.Equal(before, Raster(window));
        }
        finally { window.Close(); app.Styles.Remove(styles); await theme.SetApplicationStyleAsync("Default", false); app.Resources["SakugaReducedMotion"] = false; }
    }

    private static void Flush(Window window) { Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); Dispatcher.UIThread.RunJobs(); }
    private static byte[] Raster(Control control)
    {
        using var bitmap = new RenderTargetBitmap(new PixelSize((int)control.Bounds.Width, (int)control.Bounds.Height));
        bitmap.Render(control); using var stream = new MemoryStream(); bitmap.Save(stream); return stream.ToArray();
    }

    public static IEnumerable<object[]> Cases()
    {
        foreach (var light in new[] { false, true })
        foreach (var scale in new[] { 1.0, 1.25, 1.5, 2.0 })
        foreach (var height in new[] { 24.0, 28.0, 32.0 }) yield return new object[] { light, scale, height };
    }

    [AvaloniaTheory]
    [MemberData(nameof(Cases))]
    public async Task ProductionCompactFacesKeepFullTextLine(bool light, double scale, double height)
    {
        var app = Application.Current!;
        var styles = new StyleInclude(new Uri("avares://BMachine.UI/")) { Source = new Uri("avares://BMachine.UI/Styles/SakugaControls.axaml") };
        app.Styles.Add(styles);
        var theme = await TestLicensedSakuga.CreateThemeAsync();
        await theme.SetApplicationStyleAsync("Sakuga", false);
        theme.SetTheme(light ? BMachine.SDK.ThemeVariantType.Light : BMachine.SDK.ThemeVariantType.Dark);
        foreach (var pair in BMachine.UI.Services.ApplicationAppearance.SakugaTokens(light)) app.Resources[pair.Key] = pair.Value;
        app.Resources["SakugaReducedMotion"] = true;
        var panel = new StackPanel { Spacing = 8, Margin = new Thickness(12) };
        foreach (var variant in new[] { "primary", "Action", "secondary", "Muted", "accent", "danger", "docTool" })
            panel.Children.Add(new Button { Content = "Simpan pengaturan pekerjaan", Classes = { variant }, Width = 320, Height = height, MinHeight = 0, FontSize = 13 });
        panel.Children.Add(new TextBox { Text = "Pengaturan pekerjaan tersimpan", Width = 320, Height = height, MinHeight = 0 });
        panel.Children.Add(new ComboBox { ItemsSource = new[] { "Pengaturan pekerjaan tersimpan" }, SelectedIndex = 0, Width = 320, Height = height, MinHeight = 0 });
        panel.Children.Add(new AutoCompleteBox { Text = "Pengaturan pekerjaan tersimpan", Width = 320, Height = height, MinHeight = 0 });
        panel.Children.Add(new CheckBox { Content = "Aktifkan pengaturan pekerjaan", Width = 320, Height = height, MinHeight = 0 });
        panel.Children.Add(new ToggleButton { Classes = { "Switch" }, Content = "Aktifkan pengaturan pekerjaan", Width = 320, Height = height, MinHeight = 0 });
        // HeadlessWindowImpl has fixed RenderScaling=1. Render DPI-equivalent
        // magnification through one layout transform: RTB with non-96 DPI can
        // misalign cached text clips and must not be called monitor-DPI evidence.
        var window = new Window { Width = 360 * scale, Height = 540 * scale,
            Content = new LayoutTransformControl { Child = panel, LayoutTransform = new ScaleTransform(scale, scale) } };
        try
        {
            window.Show(); Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); Dispatcher.UIThread.RunJobs();
            var directory = Environment.GetEnvironmentVariable("BMACHINE_COMPACT_SHOTS");
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
                using var bitmap = new RenderTargetBitmap(new PixelSize((int)(360 * scale), (int)(540 * scale)));
                bitmap.Render(window); bitmap.Save(Path.Combine(directory, $"compact-{(light ? "light" : "dark")}-{height}-{scale.ToString(System.Globalization.CultureInfo.InvariantCulture)}.png"));
            }
            var failures = new List<string>();
            foreach (var control in panel.Children.OfType<Control>())
            {
                Assert.Equal(height, control.Bounds.Height);
                if (control is AutoCompleteBox)
                    foreach (var input in control.GetVisualDescendants().OfType<TextBox>())
                        if (input.Bounds.Height > height + .1) failures.Add($"AutoCompleteBox: internal input {input.Bounds.Height} exceeds compact face {height}, clipping its border");
                var labels = control.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Text?.Contains("pekerjaan") == true).ToArray();
                if (control is ToggleButton && labels.Length == 0) failures.Add("Switch: template drops label entirely");
                foreach (var text in labels)
                {
                    var lineHeight = text.TextLayout.Height;
                    if (text.Bounds.Height + .1 < lineHeight) failures.Add($"{control.GetType().Name} {string.Join(',', control.Classes)}: text box {text.Bounds} line={lineHeight}");
                    // Outline geometry uses the actual face/weight/italic, not the
                    // layout rectangle. TransformToVisual includes template offsets
                    // and render transforms before comparing against the owner.
                    var formatted = new FormattedText(text.Text!, System.Globalization.CultureInfo.InvariantCulture,
                        FlowDirection.LeftToRight, new Typeface(text.FontFamily, text.FontStyle, text.FontWeight), text.FontSize, Brushes.Black);
                    var ink = formatted.BuildGeometry(default).Bounds;
                    if (text.TransformToVisual(control) is { } matrix)
                    {
                        var painted = ink.TransformToAABB(matrix);
                        var safe = new Rect(control.Bounds.Size).Deflate(control is Button ? new Thickness(2) : default);
                        if (!safe.Inflate(.5).Contains(painted)) failures.Add($"{control.GetType().Name}: glyph ink={painted} safe={safe}");
                    }
                }
                if (control is TextBox || control is AutoCompleteBox)
                    foreach (var text in control.GetVisualDescendants().OfType<TextPresenter>())
                    {
                        if (text.Bounds.Height + .1 < text.TextLayout.Height) failures.Add($"{control.GetType().Name}: input {text.Bounds} line={text.TextLayout.Height}");
                        var formatted = new FormattedText(text.Text ?? "", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                            new Typeface(text.FontFamily, text.FontStyle, text.FontWeight), text.FontSize, Brushes.Black);
                        if (text.TransformToVisual(control) is { } matrix)
                        {
                            var ink = formatted.BuildGeometry(default).Bounds.TransformToAABB(matrix);
                            if (!new Rect(control.Bounds.Size).Deflate(1).Inflate(.5).Contains(ink)) failures.Add($"{control.GetType().Name}: input glyph ink={ink} owner={control.Bounds.Size}");
                        }
                    }
            }
            Assert.True(failures.Count == 0, string.Join("\n", failures));
        }
        finally
        {
            window.Close(); await theme.SetApplicationStyleAsync("Default", false); app.Resources["SakugaReducedMotion"] = false; app.Styles.Remove(styles);
        }
    }
}
