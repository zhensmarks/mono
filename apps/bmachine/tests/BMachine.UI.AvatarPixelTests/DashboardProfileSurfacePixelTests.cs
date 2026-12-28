using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using BMachine.UI.Controls;
using BMachine.UI.RegressionTests;
using BMachine.UI.Services;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.AvatarPixelTests;

public class DashboardProfileSurfacePixelTests
{
    [AvaloniaTheory]
    [InlineData(520, 340, false)]
    [InlineData(520, 340, true)]
    [InlineData(360, 268, true)]
    public async Task VerifiedSakugaProfileOccludesPopulatedDashboard(int width, int height, bool customAlpha)
    {
        Application.Current!.RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark;
        var theme = await TestLicensedSakuga.CreateThemeAsync();
        theme.SetTheme(BMachine.SDK.ThemeVariantType.Dark);
        await theme.SetApplicationStyleAsync("Sakuga", false);
        Assert.Equal("Sakuga", theme.ApplicationStyle);
        Assert.True(theme.Entitlement.IsLicensed);
        Application.Current!.Resources["SakugaReducedMotion"] = true;
        var vm = (DashboardViewModel)RuntimeHelpers.GetUninitializedObject(typeof(DashboardViewModel));
        vm.LogItems = new(); vm.BatchVM = new BatchViewModel(null, null);
        vm.IsBatchVisible = true; vm.SelectedTabIndex = 1;
        vm.UserName = "BENG"; vm.Greeting = "Good Evening"; vm.IsOnline = true;
        var view = new DashboardView { DataContext = vm };
        foreach (var text in view.GetLogicalDescendants().OfType<TextBlock>()) text.FontFamily = FontFamily.Default;
        var window = new Window { Width = width, Height = height, Content = view };
        if (customAlpha) window.Resources["SakugaPaperBrush"] = new SolidColorBrush(Color.FromArgb(16, 28, 24, 39)) { Opacity = .5 };
        window.Styles.Add(new StyleInclude(new Uri("avares://BMachine.UI/")) { Source = new Uri("avares://BMachine.UI/Styles/TrelloNavigation.axaml") });
        try
        {
            window.Show(); Flush(window);
            var trigger = view.FindControl<Button>("Part_ProfileNavButton")!;
            var p = trigger.TranslatePoint(new Point(trigger.Bounds.Width / 2, trigger.Bounds.Height / 2), window)!.Value;
            window.MouseDown(p, MouseButton.Left); window.MouseUp(p, MouseButton.Left); Flush(window);
            var surface = view.FindControl<Border>("ProfileDropdownSurface")!;
            Assert.True(view.IsProfileDropdownOpen);
            Assert.Equal("Overlay", SakugaSurfaceArt.GetKind(surface));
            Save(window, $"profile-sakuga-{width}x{height}-alpha-{customAlpha}.png");
            // Render the production face alone: interior alpha must be fully opaque, regardless
            // of underlying HOME/BATCH labels, drop prompt, dock or account controls.
            AssertOpaqueInterior(surface);
            AssertGreetingLayout(view, window);
        }
        finally { window.Close(); await theme.SetApplicationStyleAsync("Default", false); Application.Current!.Resources["SakugaReducedMotion"] = false; }
    }

    private static void AssertGreetingLayout(DashboardView view, Window window)
    {
        var name = view.FindControl<TextBlock>("ProfileFlyoutUserName")!;
        var greeting = view.FindControl<TextBlock>("ProfileFlyoutGreeting")!;
        var row = Assert.IsType<Grid>(greeting.Parent);
        var dot = Assert.IsType<Border>(row.Children[0]);
        var textX = greeting.TranslatePoint(default, window)!.Value.X;
        var dotX = dot.TranslatePoint(default, window)!.Value.X;
        Assert.InRange(textX - dotX - dot.Bounds.Width, 7.99, 8.01);
        var nameBottom = name.TranslatePoint(default, window)!.Value.Y + name.Bounds.Height;
        Assert.True(greeting.TranslatePoint(default, window)!.Value.Y - nameBottom >= 2.99, "Alias and greeting need a compact, positive separation");
    }

    [AvaloniaTheory]
    [InlineData("Default")]
    [InlineData("Ink")]
    [InlineData("Sakuga")]
    public async Task NarrowProfileKeepsAccountAndFooterReachable(string style)
    {
        var theme = await TestLicensedSakuga.CreateThemeAsync();
        theme.SetTheme(BMachine.SDK.ThemeVariantType.Dark);
        await theme.SetApplicationStyleAsync(style, false);
        Application.Current!.Resources["SakugaReducedMotion"] = true;
        var vm = (DashboardViewModel)RuntimeHelpers.GetUninitializedObject(typeof(DashboardViewModel));
        vm.LogItems = new(); vm.BatchVM = new BatchViewModel(null, null); vm.IsBatchVisible = true;
        vm.UserName = "BENG"; vm.Greeting = "Good Evening"; vm.IsOnline = true;
        vm.HasPendingUpdate = true; vm.PendingUpdateVersion = "99.99.99";
        vm.UpdateCheckStatus = "A long update status must remain inside the compact profile footer";
        var view = new DashboardView { DataContext = vm };
        foreach (var text in view.GetLogicalDescendants().OfType<TextBlock>()) text.FontFamily = FontFamily.Default;
        var window = new Window { Width = 220, Height = 268, Content = view };
        try
        {
            window.Show(); Flush(window);
            view.FindControl<Button>("Part_ProfileNavButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Flush(window);
            var surface = view.FindControl<Border>("ProfileDropdownSurface")!;
            var origin = surface.TranslatePoint(default, window)!.Value;
            Assert.True(origin.X + surface.Bounds.Width <= window.ClientSize.Width - 11.99, "Narrow profile must retain a right inset");
            AssertGreetingLayout(view, window);
            var scroll = view.FindControl<ScrollViewer>("ProfileFlyoutBodyScroll")!;
            scroll.ScrollToEnd(); Flush(window);
            foreach (var id in new[] { "ProfileFlyoutLogoutButton", "ProfileFlyoutCheckUpdateButton" })
            {
                var target = view.FindControl<Button>(id)!;
                var point = target.TranslatePoint(default, scroll)!.Value;
                Assert.True(point.Y >= 0 && point.Y + target.Bounds.Height <= scroll.Bounds.Height + 1, id);
                Assert.True(point.X >= 0 && point.X + target.Bounds.Width <= scroll.Bounds.Width + 1, id);
            }
            var footer = view.FindControl<Button>("ProfileFlyoutCheckUpdateButton")!;
            var status = Assert.Single(footer.GetLogicalDescendants().OfType<TextBlock>());
            var statusOrigin = status.TranslatePoint(default, footer)!.Value;
            Assert.True(statusOrigin.X >= 0 && statusOrigin.X + status.Bounds.Width <= footer.Bounds.Width, "Footer status must be measured inside the button, not clipped after unbounded horizontal measure");
            Save(window, $"profile-narrow-{style}.png");
        }
        finally { window.Close(); await theme.SetApplicationStyleAsync("Default", false); Application.Current!.Resources["SakugaReducedMotion"] = false; }
    }

    [AvaloniaTheory]
    [InlineData("Dialog")]
    [InlineData("Menu")]
    [InlineData("Overlay")]
    public void NativeFacesCoverTheirViewportWithoutChangingDimmer(string kind)
    {
        var face = new Border { Width = 248, Height = 200, Background = Brushes.White };
        // Custom alpha in manual background settings must not make an opaque popup sheet transparent.
        face.Resources["SakugaPaperBrush"] = new SolidColorBrush(Color.FromArgb(80, 48, 40, 60));
        SakugaSurfaceArt.SetKind(face, kind);
        var dimmer = new Border { Background = new SolidColorBrush(Color.FromArgb(128, 0, 0, 0)), Child = face };
        var window = new Window { Width = 320, Height = 240, Content = dimmer };
        try
        {
            window.Show(); Flush(window);
            Assert.Equal(128, Assert.IsType<SolidColorBrush>(dimmer.Background).Color.A);
            using (var pixels = Render(dimmer))
            {
                var pixel = new byte[4]; var pin = GCHandle.Alloc(pixel, GCHandleType.Pinned);
                try { pixels.CopyPixels(new PixelRect(2, 2, 1, 1), pin.AddrOfPinnedObject(), 4, 4); }
                finally { pin.Free(); }
                Assert.Equal(128, pixel[3]);
            }
            Assert.Equal(80, Assert.IsType<SolidColorBrush>(face.Resources["SakugaPaperBrush"]).Color.A);
            AssertOpaqueInterior(face);
        }
        finally { window.Close(); }
    }

    private sealed class CaptureFlyout : Flyout
    {
        public Control? Face;
        protected override Control CreatePresenter() => Face = base.CreatePresenter();
    }

    [AvaloniaFact]
    public async Task ActualPopupPresenterIsOpaqueAndDismisses()
    {
        var theme = await TestLicensedSakuga.CreateThemeAsync();
        theme.SetTheme(BMachine.SDK.ThemeVariantType.Dark);
        await theme.SetApplicationStyleAsync("Sakuga", false);
        Application.Current!.Resources["SakugaReducedMotion"] = true;
        var anchor = new Button { Content = "Open" };
        var window = new Window { Width = 360, Height = 268, Content = anchor };
        var flyout = new CaptureFlyout { Content = new Border { Width = 180, Height = 100 } };
        try
        {
            window.Show(); Flush(window); flyout.ShowAt(anchor); Flush(window);
            var face = Assert.IsType<FlyoutPresenter>(flyout.Face);
            face.Resources["SakugaPaperBrush"] = new SolidColorBrush(Color.FromArgb(32, 40, 30, 50));
            Flush(window);
            Assert.True(flyout.IsOpen);
            Assert.Equal("Dialog", SakugaSurfaceArt.GetKind(face));
            AssertOpaqueInterior(face);
            Save(face, "profile-related-popup.png");
            flyout.Hide(); Assert.False(flyout.IsOpen);
        }
        finally { flyout.Hide(); window.Close(); await theme.SetApplicationStyleAsync("Default", false); Application.Current!.Resources["SakugaReducedMotion"] = false; }
    }

    private static void AssertOpaqueInterior(Control control)
    {
        using var bitmap = Render(control);
        var bytes = new byte[bitmap.PixelSize.Width * bitmap.PixelSize.Height * 4];
        var pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        try { bitmap.CopyPixels(new PixelRect(bitmap.PixelSize), pin.AddrOfPinnedObject(), bytes.Length, bitmap.PixelSize.Width * 4); }
        finally { pin.Free(); }
        int transparent = 0;
        for (int y = 20; y < bitmap.PixelSize.Height - 20; y++)
            for (int x = 20; x < bitmap.PixelSize.Width - 20; x++)
                if (bytes[(y * bitmap.PixelSize.Width + x) * 4 + 3] != 255) transparent++;
        Assert.True(transparent == 0, $"{transparent} interior pixels expose background through the native face");
    }
    private static RenderTargetBitmap Render(Control control)
    {
        var bitmap = new RenderTargetBitmap(new PixelSize((int)Math.Ceiling(control.Bounds.Width), (int)Math.Ceiling(control.Bounds.Height)));
        bitmap.Render(control); return bitmap;
    }
    private static void Save(Control control, string filename)
    {
        if (Environment.GetEnvironmentVariable("BMACHINE_PROFILE_SHOT_DIR") is not { Length: > 0 } dir) return;
        Directory.CreateDirectory(dir); using var bitmap = Render(control); bitmap.Save(Path.Combine(dir, filename));
    }
    private static void Flush(Window window) { for (int i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); } }
}
