using System.Reflection;
using System.Runtime.CompilerServices;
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
using BMachine.UI.Controls;
using BMachine.UI.RegressionTests;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.AvatarPixelTests;

public class SakugaDropdownAndSwitchTests
{
    [AvaloniaTheory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task SettingsDropdownPaintsActualSemiTriggerAndAcceptsKeyboardSelection(bool light, bool reduced)
    {
        await WithSakuga(light, reduced, async theme =>
        {
            var db = new FakeDatabase();
            await db.SetAsync(BMachine.UI.Services.ApplicationAppearance.SettingKey, "Sakuga");
            await db.SetAsync("Settings.Appearance.Sakuga.Motion", "Full");
            await db.SetAsync("Settings.Appearance.Sakuga.ReducedMotion", reduced ? "True" : "False");
            var model = new SettingsViewModel(db, () => { }, themeService: theme, allowExternalIntegrations: false);
            await model.InitializationTask;
            theme.SetTheme(light ? BMachine.SDK.ThemeVariantType.Light : BMachine.SDK.ThemeVariantType.Dark);
            model.SelectedMenuIndex = 1;
            var view = new SettingsView { DataContext = model };
            var window = new Window { Width = 900, Height = 720, Content = view };
            try
            {
                window.Show(); Flush(window);
                var combo = view.FindControl<ComboBox>("SakugaMotionComboBox")!;
                combo.BringIntoView(); Flush(window);
                Assert.True(combo.IsEffectivelyVisible);
                var face = Part<Border>(combo, "Background");
                var glyph = Part<PathIcon>(combo, "DropDownGlyph");
                var content = Part<ContentPresenter>(combo, "ContentPresenter");
                var ink = ColorOf(combo.FindResource("SakugaInkBrush"));
                var paper = ColorOf(combo.FindResource("SakugaPaperBrush"));
                Assert.Equal(paper, ColorOf(face.Background));
                Assert.Equal(ink, ColorOf(face.BorderBrush));
                Assert.Equal(ink, ColorOf(content.Foreground));
                var label = Assert.IsType<TextBlock>(content.Child);
                Assert.Equal(ink, ColorOf(label.Foreground));
                Assert.Equal(FontWeight.Bold, label.FontWeight);
                Assert.Equal(ink, ColorOf(glyph.Foreground));
                Assert.Equal(new Rect(0, 0, 12, 8), glyph.Data!.Bounds);
                Assert.Equal(new Thickness(2), face.BorderThickness);
                Assert.Equal(new CornerRadius(8), face.CornerRadius);
                Assert.NotEqual(default, face.BoxShadow);
                SaveControl(combo, $"trigger-katana-{light}-{reduced}");
                var selection = combo.SelectedItem;
                Assert.True(combo.Focus(NavigationMethod.Tab));
                window.KeyPressQwerty(PhysicalKey.F4, RawInputModifiers.None); Flush(window);
                var popup = Part<Popup>(combo, "PART_Popup");
                Assert.True(popup.IsOpen);
                var sheet = Assert.IsType<Border>(popup.Child);
                Assert.Equal(paper, ColorOf(sheet.Background));
                Assert.Equal(180, Assert.IsType<RotateTransform>(glyph.RenderTransform).Angle);
                SaveControl(sheet, $"popup-katana-{light}-{reduced}");
                window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None); Flush(window);
                Assert.False(combo.IsDropDownOpen);
                Assert.Equal(selection, combo.SelectedItem);
                window.KeyPressQwerty(PhysicalKey.F4, RawInputModifiers.None); Flush(window);
                var direction = combo.SelectedIndex < combo.ItemCount - 1 ? PhysicalKey.ArrowDown : PhysicalKey.ArrowUp;
                window.KeyPressQwerty(direction, RawInputModifiers.None);
                window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None); Flush(window);
                Assert.False(combo.IsDropDownOpen);
                Assert.NotEqual(selection, combo.SelectedItem);
                Assert.Equal(model.SakugaMotion, combo.SelectedItem);
            }
            finally { window.Close(); }
        });
    }

    [AvaloniaTheory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task DashboardSidePanelUsesSharedPaintButOnlyOuterRowHandlesInput(bool light, bool reduced)
    {
        await WithSakuga(light, reduced, async _ =>
        {
            var vm = (DashboardViewModel)RuntimeHelpers.GetUninitializedObject(typeof(DashboardViewModel));
            vm.LogItems = new(); vm.BatchVM = new BatchViewModel(null, null);
            vm.IsLogPanelOpen = false;
            var view = new DashboardView { DataContext = vm };
            var window = new Window { Width = 850, Height = 640, Content = view };
            try
            {
                window.Show(); Flush(window);
                var open = view.FindControl<Button>("Part_ProfileNavButton")!;
                Click(window, open);
                Assert.True(view.IsProfileDropdownOpen);
                var row = view.FindControl<ToggleButton>("ProfileFlyoutSidePanelToggle")!;
                var face = row.GetVisualDescendants().OfType<ToggleButton>().Single(t => t.Classes.Contains("Switch"));
                var mark = Part<SakugaControlMark>(face, "PaintedSwitch");
                Assert.False(face.Focusable);
                Assert.False(face.IsHitTestVisible);
                Assert.False(face.IsChecked);
                Assert.Equal(44, mark.Bounds.Width);
                Assert.False(row.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("profileSidePanelLegacy")).IsVisible);
                AssertFullFrame(mark, 0, new Rect(mark.Bounds.Size));
                vm.IsLogPanelOpen = true;
                Assert.True(face.IsChecked);
                if (!reduced) Assert.InRange(ReadFrame(mark), 0, 41);
                else Assert.Equal(42, ReadFrame(mark));
                if (reduced) AssertFullFrame(mark, 42, new Rect(mark.Bounds.Size));
                vm.IsLogPanelOpen = false;
                Click(window, face);
                Assert.True(vm.IsLogPanelOpen);
                Assert.False(view.IsProfileDropdownOpen);
                Click(window, open);
                Assert.True(row.IsChecked);
                Assert.True(face.IsChecked);
                if (!reduced)
                {
                    // Advance the real attached control's frame to the authored rest pose.
                    await Task.Delay(1450);
                    Flush(window);
                }
                AssertFullFrame(mark, 42, new Rect(mark.Bounds.Size));
                Save(window, $"profile-switch-{light}-{reduced}");
                Assert.True(row.Focus(NavigationMethod.Tab));
                window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
                window.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None); Flush(window);
                Assert.False(vm.IsLogPanelOpen);
                Assert.False(view.IsProfileDropdownOpen);
            }
            finally { window.Close(); }
        });
    }

    [AvaloniaFact]
    public async Task SemiNativeToggleSwitchPaintsBothUncroppedEndpoints()
    {
        await WithSakuga(light: false, reduced: true, _ =>
        {
            var toggle = new ToggleSwitch { IsChecked = false, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center };
            var window = new Window { Width = 240, Height = 160, Content = toggle };
            try
            {
                window.Show(); Flush(window);
                var mark = Assert.Single(AdornerLayer.GetAdornerLayer(toggle)!.Children.OfType<SakugaToggleVisual>());
                var track = Part<Border>(toggle, "SwitchBackgroundBorder");
                var slot = new Rect(track.TranslatePoint(default, mark)!.Value, track.Bounds.Size);
                Assert.Equal(0, mark.Frame);
                AssertCanvas(0, slot, mark.Render);
                toggle.IsChecked = true;
                Assert.False(mark.IsScheduled);
                Assert.Equal(42, mark.Frame);
                AssertCanvas(42, slot, mark.Render);
            }
            finally { window.Close(); }
            return Task.CompletedTask;
        });
    }

    [AvaloniaFact]
    public void NativeSwitchAndTemplateSwitchShareAnUncroppedUpstreamCanvas()
    {
        var method = typeof(SakugaToggleVisual).GetMethod("DrawPaintedFrame", BindingFlags.Static | BindingFlags.NonPublic)!;
        var track = new Rect(20, 40, 44, 24);
        foreach (var frame in new[] { 0, 11, 21, 42 })
        {
            AssertCanvas(frame, track, dc => method.Invoke(null, new object[] { dc, frame, track, 1d }));
        }
    }

    private static int ReadFrame(SakugaControlMark mark) => (int)typeof(SakugaControlMark)
        .GetProperty("Frame", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(mark)!;

    private static void AssertFullFrame(SakugaControlMark mark, int frame, Rect track)
    {
        Assert.Equal(frame, ReadFrame(mark));
        AssertCanvas(frame, track, mark.Render);
    }

    private static void AssertCanvas(int frame, Rect track, Action<DrawingContext> paint)
    {
        var scale = track.Width / 108;
        var canvas = new Rect(track.Center.X - 75 * scale, track.Center.Y - 115.6 * scale, 150 * scale, 162.5 * scale);
        var getFrame = typeof(SakugaToggleVisual).GetNestedType("PaintedFrames", BindingFlags.NonPublic)!
            .GetMethod("Get", BindingFlags.Static | BindingFlags.NonPublic)!;
        var (image, source) = ((Bitmap, Rect))getFrame.Invoke(null, new object[] { frame, (int)Math.Ceiling(canvas.Width) })!;
        var expected = Raster(dc => dc.DrawImage(image, source, canvas));
        Assert.NotEqual(Raster(_ => { }), expected);
        Assert.Equal(expected, Raster(paint));
    }

    private static byte[] Raster(Action<DrawingContext> paint)
    {
        using var bitmap = new RenderTargetBitmap(new PixelSize(144, 144));
        var probe = new PaintProbe(paint);
        probe.Measure(new Size(144, 144));
        probe.Arrange(new Rect(0, 0, 144, 144));
        bitmap.Render(probe);
        using var png = new MemoryStream();
        bitmap.Save(png);
        return png.ToArray();
    }

    private sealed class PaintProbe(Action<DrawingContext> paint) : Control
    {
        public override void Render(DrawingContext context)
        {
            using var offset = context.PushTransform(Matrix.CreateTranslation(45, 45));
            paint(context);
        }
    }

    private static async Task WithSakuga(bool light, bool reduced, Func<BMachine.UI.Services.ThemeService, Task> verify)
    {
        var app = Application.Current!;
        var semi = Include("avares://Semi.Avalonia/Themes/Index.axaml");
        var faces = Include("avares://BMachine.UI/Styles/SakugaControls.axaml");
        app.Styles.Add(semi); app.Styles.Add(faces);
        var theme = await TestLicensedSakuga.CreateThemeAsync();
        theme.SetTheme(light ? BMachine.SDK.ThemeVariantType.Light : BMachine.SDK.ThemeVariantType.Dark);
        await theme.SetApplicationStyleAsync("Sakuga", false);
        app.Resources["SakugaMotion"] = "Full";
        app.Resources["SakugaReducedMotion"] = reduced;
        try { await verify(theme); }
        finally
        {
            await theme.SetApplicationStyleAsync("Default", false);
            app.Resources["SakugaReducedMotion"] = false;
            app.Styles.Remove(faces); app.Styles.Remove(semi);
        }
    }

    private static StyleInclude Include(string source) => new(new Uri(source)) { Source = new Uri(source) };
    private static T Part<T>(Control owner, string name) where T : Control =>
        owner.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
    private static Color ColorOf(object? brush) => Assert.IsAssignableFrom<ISolidColorBrush>(brush).Color;
    private static void Click(Window window, Control control)
    {
        var point = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(point, MouseButton.Left); window.MouseUp(point, MouseButton.Left); Flush(window);
    }
    private static void Flush(Window window) { Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); Dispatcher.UIThread.RunJobs(); }
    private static void SaveControl(Control control, string name)
    {
        if (Environment.GetEnvironmentVariable("BMACHINE_POLISH_SHOTS") is not { } dir) return;
        Directory.CreateDirectory(dir);
        using var image = new RenderTargetBitmap(PixelSize.FromSize(control.Bounds.Size, 1));
        image.Render(control);
        image.Save(Path.Combine(dir, name + ".png"));
    }
    private static void Save(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("BMACHINE_POLISH_SHOTS") is not { } dir) return;
        Directory.CreateDirectory(dir);
        using var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        frame.Save(Path.Combine(dir, name + ".png"));
    }
}
