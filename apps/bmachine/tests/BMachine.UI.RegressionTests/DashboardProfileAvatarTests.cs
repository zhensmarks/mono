using System.Reflection;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using BMachine.UI.Messages;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using CommunityToolkit.Mvvm.Messaging;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class DashboardProfileAvatarTests
{
    private static DashboardViewModel Model(string? avatarSource = null)
    {
        var vm = (DashboardViewModel)RuntimeHelpers.GetUninitializedObject(typeof(DashboardViewModel));
        vm.LogItems = new();
        vm.BatchVM = new BatchViewModel(null, null);
        vm.IsBatchVisible = true;
        vm.IsFolderLockerVisible = true;
        vm.UserName = "Verification Profile";
        vm.Greeting = "Good evening";
        vm.IsOnline = true;
        if (avatarSource is not null) LoadAvatar(vm, avatarSource);
        return vm;
    }

    private static void LoadAvatar(DashboardViewModel vm, string source) =>
        typeof(DashboardViewModel)
            .GetMethod("LoadAvatarImage", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(vm, new object[] { source });

    private static (Window Window, DashboardView View, Button Profile) Show(int width, string? avatarSource, int height = 700)
    {
        var view = new DashboardView { DataContext = Model(avatarSource) };
        foreach (var text in view.GetLogicalDescendants().OfType<TextBlock>()) text.FontFamily = FontFamily.Default;
        var window = new Window { Width = width, Height = height, Content = view };
        window.Styles.Add(new StyleInclude(new Uri("avares://BMachine.UI/"))
        {
            Source = new Uri("avares://BMachine.UI/Styles/TrelloNavigation.axaml")
        });
        window.Show();
        SettingsSidebarResizeTests.Flush(window);
        return (window, view, view.FindControl<Button>("Part_ProfileNavButton")!);
    }

    private static void Click(Window window, Control target)
    {
        var point = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        SettingsSidebarResizeTests.Flush(window);
    }

    private static Grid Overlay(DashboardView view) => view.FindControl<Grid>("ProfileDropdownOverlay")!;
    private static Border Surface(DashboardView view) => view.FindControl<Border>("ProfileDropdownSurface")!;

    private static void OpenOverlay(Window window, DashboardView view, Button profile)
    {
        Assert.False(Overlay(view).IsVisible, "dropdown starts hidden");
        Click(window, profile);
        Assert.True(Overlay(view).IsVisible, "profile avatar click must open the in-window dropdown");
        Assert.True(Overlay(view).IsEffectivelyVisible);
    }

    private static T Named<T>(Control root, string name) where T : Control
    {
        var match = root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name)
                    ?? root.GetLogicalDescendants().OfType<T>().FirstOrDefault(c => c.Name == name);
        Assert.NotNull(match);
        return match!;
    }

    private static Point OriginInWindow(Control control, Window window)
    {
        var translated = control.TranslatePoint(default, window);
        if (translated.HasValue) return translated.Value;
        var controlScreen = control.PointToScreen(default);
        var windowScreen = window.PointToScreen(default);
        return new Point(controlScreen.X - windowScreen.X, controlScreen.Y - windowScreen.Y);
    }

    [AvaloniaTheory]
    [InlineData(520, 340)]
    [InlineData(640, 340)]
    [InlineData(880, 340)]
    [InlineData(1200, 340)]
    [InlineData(520, 700)]
    [InlineData(640, 700)]
    [InlineData(880, 700)]
    [InlineData(1200, 700)]
    public void OriginalAvatarIdentityParentAndBoundsStayUnchangedTwentyToggles(int width, int height)
    {
        var (window, view, profile) = Show(width, "preset:avatar_ink.png", height);
        try
        {
            var frame = Named<Border>(profile, "ProfileNavAvatarFrame");
            var image = Named<Image>(profile, "ProfileNavAvatarImage");
            var buttonParent = profile.GetVisualParent();
            var frameParent = frame.GetVisualParent();
            var imageParent = image.GetVisualParent();
            var bounds = frame.Bounds;
            var origin = OriginInWindow(frame, window);
            var buttonBounds = profile.Bounds;
            var source = image.Source;
            var originalClicks = 0;
            profile.Click += (_, _) => originalClicks++;
            for (var i = 0; i < 20; i++)
            {
                Click(window, profile);
                Assert.True(view.IsProfileDropdownOpen);
                Assert.Same(frame, Named<Border>(profile, "ProfileNavAvatarFrame"));
                Assert.Same(image, Named<Image>(profile, "ProfileNavAvatarImage"));
                Assert.Same(buttonParent, profile.GetVisualParent());
                Assert.Same(frameParent, frame.GetVisualParent());
                Assert.Same(imageParent, image.GetVisualParent());
                Assert.Same(source, image.Source);
                Assert.Equal(bounds, frame.Bounds);
                Assert.Equal(buttonBounds, profile.Bounds);
                Assert.Equal(origin, OriginInWindow(frame, window));
                Assert.True(frame.IsVisible && frame.IsEffectivelyVisible && image.IsEffectivelyVisible);
                Assert.DoesNotContain(Surface(view).GetVisualDescendants(), c => c is Image);
                Assert.NotNull(Overlay(view).Clip);
                AssertCard(view, window);
                var name = Named<TextBlock>(Surface(view), "ProfileFlyoutUserName");
                var gap = OriginInWindow(name, window).X - (OriginInWindow(frame, window).X + frame.Bounds.Width);
                Assert.InRange(gap, 8, 12);
                Click(window, profile);
                Assert.False(view.IsProfileDropdownOpen);
                Assert.Equal(bounds, frame.Bounds);
                Assert.Equal(origin, OriginInWindow(frame, window));
                Assert.True(frame.IsEffectivelyVisible);
            }
            Assert.Equal(40, originalClicks);
        }
        finally { window.Close(); }
    }

    private static void AssertCard(DashboardView view, Window window)
    {
        var surface = Surface(view);
        var origin = OriginInWindow(surface, window);
        Assert.InRange(surface.Bounds.Width, 236, 248);
        Assert.True(origin.X >= 12 && origin.Y >= 12);
        Assert.True(window.ClientSize.Width - origin.X - surface.Bounds.Width >= 11.99);
        Assert.True(window.ClientSize.Height - origin.Y - surface.Bounds.Height >= 11.99);
        Assert.Equal(Assert.IsType<SolidColorBrush>(view.FindResource("CardBackgroundBrush")).Color,
            Assert.IsType<SolidColorBrush>(surface.Background).Color);
        Assert.Null(Named<Border>(surface, "ProfileFlyoutHeader").Background);
        Assert.DoesNotContain(surface.GetVisualDescendants().OfType<Border>(), b => b.Background is LinearGradientBrush);
        Assert.Equal("PERSONAL WORKSPACE", Named<TextBlock>(surface, "ProfileFlyoutWorkspace").Text);
        Assert.True(Named<Button>(surface, "ProfileFlyoutCheckUpdateButton").IsEffectivelyVisible);
    }

    [AvaloniaTheory]
    [InlineData(520)]
    [InlineData(880)]
    public void LongNameAndThemedHeaderPaddingCannotMoveTheOriginalAvatar(int width)
    {
        var (window, view, profile) = Show(width, "preset:avatar_ink.png");
        try
        {
            var vm = (DashboardViewModel)view.DataContext!;
            vm.UserName = "Bartholomew Alexander Wijayakusuma Pratama";
            vm.Greeting = "Good evening — welcome back to your personal workspace";
            var frame = Named<Border>(profile, "ProfileNavAvatarFrame");
            var origin = OriginInWindow(frame, window);
            Named<Button>(Surface(view), "ProfileFlyoutHeaderToggle").Padding = new Thickness(16, 8);
            OpenOverlay(window, view, profile);
            Assert.Equal(origin, OriginInWindow(frame, window));
            AssertCard(view, window);
            var name = Named<TextBlock>(Surface(view), "ProfileFlyoutUserName");
            Assert.Equal(TextWrapping.Wrap, name.TextWrapping);
            Assert.Equal(TextTrimming.None, name.TextTrimming);
            Assert.True(name.Bounds.Height > name.FontSize * 2);
            Click(window, Named<Button>(Surface(view), "ProfileFlyoutHeaderToggle"));
            Assert.False(view.IsProfileDropdownOpen);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void FallbackAndPresetSwitchUpdateOnlyTheOriginalControl()
    {
        var (window, view, profile) = Show(640, null);
        try
        {
            var image = Named<Image>(profile, "ProfileNavAvatarImage");
            var fallback = Named<PathIcon>(profile, "ProfileNavAvatarFallback");
            OpenOverlay(window, view, profile);
            Assert.True(fallback.IsEffectivelyVisible);
            LoadAvatar((DashboardViewModel)view.DataContext!, "preset:avatar_ink.png");
            SettingsSidebarResizeTests.Flush(window);
            Assert.True(image.IsEffectivelyVisible);
            Assert.False(fallback.IsEffectivelyVisible);
            var source = image.Source;
            LoadAvatar((DashboardViewModel)view.DataContext!, "preset:avatar_07.png");
            SettingsSidebarResizeTests.Flush(window);
            Assert.NotSame(source, image.Source);
            Assert.True(image.IsEffectivelyVisible);
            Assert.DoesNotContain(Surface(view).GetVisualDescendants(), c => c is Image);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void UpdateBannerStaysPreservedInDropdown()
    {
        var (window, view, profile) = Show(1200, "preset:avatar_ink.png");
        try
        {
            var vm = (DashboardViewModel)view.DataContext!;
            vm.HasPendingUpdate = true;
            vm.PendingUpdateVersion = "9.9.9";
            OpenOverlay(window, view, profile);
            var surface = Surface(view);
            var banner = Named<Button>(surface, "ProfileFlyoutUpdateButton");
            Assert.True(banner.IsVisible && banner.IsEffectivelyVisible);
            var labels = banner.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text).ToArray();
            Assert.Contains("Pembaruan tersedia", labels);
            Assert.Contains("Versi 9.9.9", labels);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void OutsideClickEscapeAndNavCloseDropdown()
    {
        var (window, view, profile) = Show(1200, "preset:avatar_ink.png");
        try
        {
            var overlay = Overlay(view);

            // Outside click on the transparent dismiss layer closes the dropdown.
            OpenOverlay(window, view, profile);
            var outside = new Point(window.ClientSize.Width - 10, window.ClientSize.Height / 2);
            window.MouseDown(outside, MouseButton.Left);
            window.MouseUp(outside, MouseButton.Left);
            SettingsSidebarResizeTests.Flush(window);
            Assert.False(overlay.IsVisible, "outside click must close the dropdown");

            // Hidden overlay must not block clicks outside: a card tab still receives clicks.
            var tabs = view.GetLogicalDescendants().OfType<RadioButton>()
                .Where(t => t.GroupName == "NavTabs" && t.IsVisible).ToArray();
            var batch = tabs.Single(t => t.GetLogicalDescendants().OfType<TextBlock>().Any(x => x.Text == "BATCH"));
            Click(window, batch);
            Assert.True(batch.IsChecked);
            Assert.False(overlay.IsVisible);

            // Escape closes the dropdown.
            OpenOverlay(window, view, profile);
            window.KeyPress(Key.Escape, RawInputModifiers.None);
            SettingsSidebarResizeTests.Flush(window);
            Assert.False(overlay.IsVisible, "Escape must close the dropdown");

            // Clicking a nav tab while open dismisses the overlay.
            OpenOverlay(window, view, profile);
            var home = tabs.Single(t => t.GetLogicalDescendants().OfType<TextBlock>().Any(x => x.Text == "HOME"));
            Click(window, home);
            Assert.False(overlay.IsVisible, "nav selection must close the dropdown");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void DropdownActionsRouteAndCloseOverlay()
    {
        var (window, view, profile) = Show(1200, "preset:avatar_ink.png");
        try
        {
            var vm = (DashboardViewModel)view.DataContext!;
            var overlay = Overlay(view);

            // Side Panel toggle opens the log panel and closes the dropdown.
            OpenOverlay(window, view, profile);
            var sidePanel = Named<ToggleButton>(Surface(view), "ProfileFlyoutSidePanelToggle");
            Click(window, sidePanel);
            Assert.True(vm.IsLogPanelOpen);
            Assert.False(overlay.IsVisible);

            // Settings routes through the VM command (raises OpenSettingsRequested).
            var settingsRequested = false;
            vm.OpenSettingsRequested += () => settingsRequested = true;
            OpenOverlay(window, view, profile);
            Click(window, Named<Button>(Surface(view), "ProfileFlyoutSettingsButton"));
            Assert.True(settingsRequested, "Settings action must route to OpenSettingsRequested");
            Assert.False(overlay.IsVisible);

            // Log Out routes through the VM command (sends OpenExitConfirmMessage).
            var logoutMessage = false;
            var recipient = new object();
            WeakReferenceMessenger.Default.Register<OpenExitConfirmMessage>(recipient, (_, _) => logoutMessage = true);
            try
            {
                OpenOverlay(window, view, profile);
                Click(window, Named<Button>(Surface(view), "ProfileFlyoutLogoutButton"));
                Assert.True(logoutMessage, "Log Out action must send OpenExitConfirmMessage");
                Assert.False(overlay.IsVisible);
            }
            finally { WeakReferenceMessenger.Default.Unregister<OpenExitConfirmMessage>(recipient); }

            // Report Bug action closes the dropdown (dialog opens non-blocking).
            OpenOverlay(window, view, profile);
            Click(window, Named<Button>(Surface(view), "ProfileFlyoutReportBugButton"));
            Assert.False(overlay.IsVisible);
        }
        finally { window.Close(); }
    }
}