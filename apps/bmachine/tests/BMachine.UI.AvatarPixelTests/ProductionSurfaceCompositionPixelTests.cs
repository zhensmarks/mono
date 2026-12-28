using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BMachine.App.ViewModels;
using BMachine.App.Views;
using BMachine.UI.Controls;
using BMachine.UI.Models;
using BMachine.UI.RegressionTests;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.AvatarPixelTests;

/// <summary>Use compositor frames, not only immediate RenderTargetBitmap: DrawingBrush
/// server content is captured when first referenced and differs from immediate drawing.</summary>
public class ProductionSurfaceCompositionPixelTests
{
    public static IEnumerable<object[]> Matrix =>
        from profile in new[] { true, false }
        from light in new[] { false, true }
        from motion in new[] { false, true }
        select new object[] { profile, light, motion };

    [AvaloniaTheory, MemberData(nameof(Matrix))]
    public async Task PopulatedProductionOverlaysHaveOpaqueBackingAcrossOpenMotionAndResize(bool profile, bool light, bool motion)
    {
        string? previousRoot = Environment.GetEnvironmentVariable("BMACHINE_APPDATA_ROOT");
        string root = Path.Combine(Path.GetTempPath(), "surface-composition-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        Environment.SetEnvironmentVariable("BMACHINE_APPDATA_ROOT", root);
        var app = Application.Current!;
        var theme = await TestLicensedSakuga.CreateThemeAsync();
        theme.SetTheme(light ? BMachine.SDK.ThemeVariantType.Light : BMachine.SDK.ThemeVariantType.Dark);
        await theme.SetApplicationStyleAsync("Sakuga", false);
        app.Resources["SakugaMotion"] = "Full";
        app.Resources["SakugaReducedMotion"] = !motion;
        app.Resources["BoolToColorConverter"] = new BMachine.UI.Converters.BoolToColorConverter();
        var styles = new StyleInclude(new Uri("avares://BMachine.UI/")) { Source = new Uri("avares://BMachine.UI/Styles/SakugaControls.axaml") };
        app.Styles.Add(styles);
        var database = new FakeDatabase();
        var editing = new EditingCardListViewModel(database);
        var revision = new RevisionCardListViewModel(database);
        var late = new LateCardListViewModel(database);
        for (int i = 0; i < 5; i++)
        {
            editing.Cards.Add(new TrelloCard { Id = "synthetic-edit-" + i, Name = "EDITING populated production card " + i, Pos = 1000 + i * 1000 });
            revision.Cards.Add(new TrelloCard { Id = "synthetic-rev-" + i, Name = "REVIS populated production card " + i, Pos = 1000 + i * 1000 });
        }
        var board = new UnifiedTrelloView { DataContext = new UnifiedTrelloViewModel(database, editing, revision, late) { IsEmbedded = true } };
        var dashboardVM = (DashboardViewModel)RuntimeHelpers.GetUninitializedObject(typeof(DashboardViewModel));
        dashboardVM.LogItems = new(); dashboardVM.BatchVM = new BatchViewModel(null, null);
        dashboardVM.UserName = "BENG"; dashboardVM.Greeting = "Good Evening"; dashboardVM.IsOnline = true;
        dashboardVM.CurrentEmbeddedView = board; dashboardVM.IsEmbeddedViewOpen = true;
        var dashboard = new DashboardView { DataContext = dashboardVM };
        var mainVM = (MainWindowViewModel)RuntimeHelpers.GetUninitializedObject(typeof(MainWindowViewModel));
        var window = new MainWindow { Width = 800, Height = 600, DataContext = mainVM };
        window.FindControl<ContentControl>("ViewHost")!.Content = dashboard;
        foreach (var text in window.GetLogicalDescendants().OfType<TextBlock>()) text.FontFamily = FontFamily.Default;
        Border? backing = null;
        Grid? overlayParent = null;
        try
        {
            window.Show(); Flush(window);
            Assert.Contains(board.GetVisualDescendants().OfType<Border>(), b => b.Name == "CardContainer" && b.IsEffectivelyVisible);
            var surface = profile ? dashboard.FindControl<Border>("ProfileDropdownSurface")! : window.FindControl<Border>("LogoutDialogSurface")!;
            Assert.False(surface.IsEffectivelyVisible);
            // Reproduce the native first-reference-before-first-visible-layout ordering.
            // This uses the real compositor/Skia, not a simulated DrawingBrush implementation.
            var probe = new Border { Width = 8, Height = 8, Background = surface.Background, ZIndex = 2000 };
            var mainRoot = window.FindControl<Grid>("MainRoot")!;
            mainRoot.Children.Add(probe); Flush(window); probe.IsVisible = false;
            if (profile) dashboard.FindControl<Button>("Part_ProfileNavButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            else mainVM.IsExitConfirmOpen = true;
            Flush(window);
            Assert.True(surface.IsEffectivelyVisible);
            Assert.Equal("Overlay", SakugaSurfaceArt.GetKind(surface));
            if (motion) Assert.True(Animating(surface));
            foreach (var size in new[] { new Size(800, 600), new Size(520, 340), new Size(520, 240) })
            {
                window.Width = size.Width; window.Height = size.Height; Flush(window);
                AssertOpaqueEveryInteriorPixel(surface);
                Save(window, $"{(profile ? "profile" : "logout")}-{(light ? "light" : "dark")}-{(motion ? "motion" : "still")}-{size.Width}x{size.Height}.png");
            }
            if (motion)
            {
                await Task.Delay(170); Pump(surface); Flush(window);
                AssertOpaqueEveryInteriorPixel(surface);
                await Task.Delay(320); Pump(surface); Flush(window);
                Assert.False(Animating(surface));
                AssertOpaqueEveryInteriorPixel(surface);
            }
            // Test the cached native compositor backing itself, including ALL interior
            // pixels, by changing a full-size high-contrast backplate behind the surface.
            // Keep the production text/actions above it and the real dimmer unchanged.
            var overlay = profile ? dashboard.FindControl<Grid>("ProfileDropdownOverlay")! : window.FindControl<Grid>("LogoutDialogOverlay")!;
            overlayParent = Assert.IsType<Grid>(overlay.Parent);
            backing = new Border { Background = Brushes.Magenta, ZIndex = overlay.ZIndex - 1 };
            Grid.SetRowSpan(backing, 10); Grid.SetColumnSpan(backing, 10);
            overlayParent.Children.Add(backing);
            foreach (var size in new[] { new Size(800, 600), new Size(520, 340), new Size(520, 240) })
            {
                window.Width = size.Width; window.Height = size.Height;
                backing.Background = Brushes.Magenta; Flush(window);
                using var magenta = window.CaptureRenderedFrame()!;
                backing.Background = Brushes.Lime; Flush(window);
                using var lime = window.CaptureRenderedFrame()!;
                string id = $"{(profile ? "profile" : "logout")}-{(light ? "light" : "dark")}-{(motion ? "motion" : "still")}-{size.Width}x{size.Height}";
                if (Environment.GetEnvironmentVariable("BMACHINE_SURFACE_COMPOSITION_SHOTS") is { Length: > 0 } shots)
                {
                    magenta.Save(Path.Combine(shots, id + "-backplate-magenta.png"));
                    lime.Save(Path.Combine(shots, id + "-backplate-lime.png"));
                }
                AssertUnchangedInterior(surface, window, magenta, lime, id);
            }
            backing.IsVisible = false;
            Assert.Equal(1, surface.Opacity);
            Assert.All(surface.GetVisualAncestors(), a => Assert.Equal(1, a.Opacity));
            // Removing Sakuga restores the native background and transform bindings.
            await theme.SetApplicationStyleAsync("Default", false); Flush(window);
            Assert.Null(SakugaSurfaceArt.GetKind(surface));
            Assert.IsNotType<DrawingBrush>(surface.Background);
            Assert.False(Animating(surface));
            if (!profile)
            {
                mainVM.CancelExitCommand.Execute(null); Flush(window);
                Assert.False(window.FindControl<Grid>("LogoutDialogOverlay")!.IsVisible);
            }
        }
        finally
        {
            if (backing != null) overlayParent?.Children.Remove(backing);
            window.Close(); app.Styles.Remove(styles);
            await theme.SetApplicationStyleAsync("Default", false);
            app.Resources["SakugaReducedMotion"] = false;
            Environment.SetEnvironmentVariable("BMACHINE_APPDATA_ROOT", previousRoot);
            try { Directory.Delete(root, true); } catch { }
        }
    }

    private static bool Animating(Control c) => (bool)typeof(SakugaSurfaceArt).GetMethod("IsAnimating", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.Invoke(null, new object[] { c })!;
    private static void Pump(Control c) => typeof(SakugaSurfaceArt).GetMethod("PumpActiveFrame", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.Invoke(null, new object[] { c });
    private static byte[] Pixels(Bitmap bitmap)
    {
        var pixels = new byte[bitmap.PixelSize.Width * bitmap.PixelSize.Height * 4];
        var pin = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try { bitmap.CopyPixels(new PixelRect(bitmap.PixelSize), pin.AddrOfPinnedObject(), pixels.Length, bitmap.PixelSize.Width * 4); }
        finally { pin.Free(); }
        return pixels;
    }
    private static void AssertOpaqueEveryInteriorPixel(Border surface)
    {
        using var bitmap = new RenderTargetBitmap(new PixelSize((int)Math.Ceiling(surface.Bounds.Width), (int)Math.Ceiling(surface.Bounds.Height)));
        // Render exactly the native backing, independently of the landing translation,
        // foreground content and external DropShadowEffect.
        var backing = new Border { Background = surface.Background };
        backing.Measure(surface.Bounds.Size); backing.Arrange(new Rect(surface.Bounds.Size));
        bitmap.Render(backing);
        var bytes = Pixels(bitmap); int exposed = 0;
        for (int y = 4; y < bitmap.PixelSize.Height - 4; y++)
            for (int x = 4; x < bitmap.PixelSize.Width - 4; x++)
                if (bytes[(y * bitmap.PixelSize.Width + x) * 4 + 3] != 255) exposed++;
        Assert.True(exposed == 0, $"{surface.Name}: {exposed} interior pixels have incomplete backing");
    }
    private static void AssertUnchangedInterior(Border surface, Window window, Bitmap first, Bitmap second, string id)
    {
        var a = Pixels(first); var b = Pixels(second);
        var point = surface.TranslatePoint(default, window)!.Value;
        int different = 0, measured = 0;
        for (int y = (int)Math.Ceiling(point.Y) + 4; y < (int)Math.Floor(point.Y + surface.Bounds.Height) - 4; y++)
            for (int x = (int)Math.Ceiling(point.X) + 4; x < (int)Math.Floor(point.X + surface.Bounds.Width) - 4; x++)
            {
                // The existing profile intentionally clips an aperture around the original
                // navigation avatar. It is not part of the sheet body or its hit targets.
                if (surface.GetVisualAncestors().OfType<Control>().Any(c => c.Clip is { } clip &&
                    !clip.FillContains(window.TranslatePoint(new Point(x + .5, y + .5), c)!.Value))) continue;
                int p = (y * first.PixelSize.Width + x) * 4; measured++;
                if (a[p] != b[p] || a[p + 1] != b[p + 1] || a[p + 2] != b[p + 2]) different++;
            }
        Assert.True(measured > 1000);
        if (Environment.GetEnvironmentVariable("BMACHINE_SURFACE_COMPOSITION_SHOTS") is { Length: > 0 } dir)
            File.AppendAllText(Path.Combine(dir, "measurements.jsonl"), System.Text.Json.JsonSerializer.Serialize(new { id, measured, different }) + Environment.NewLine);
        Assert.True(different == 0, $"{surface.Name}: compositor leaked the backplate through {different}/{measured} interior pixels");
    }
    private static void Flush(Window window)
    {
        for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
    }
    private static void Save(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("BMACHINE_SURFACE_COMPOSITION_SHOTS") is not { Length: > 0 } dir) return;
        Directory.CreateDirectory(dir); using var frame = window.CaptureRenderedFrame()!; frame.Save(Path.Combine(dir, name));
    }
}
