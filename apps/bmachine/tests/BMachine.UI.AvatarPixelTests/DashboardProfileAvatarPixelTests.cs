using System.Reflection;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.AvatarPixelTests;

/// <summary>
/// Pixel checks for t_5ffc7878: opening the Dashboard profile dropdown must not move or
/// alter the avatar. Closed and open frames are rendered with Skia and compared inside
/// the opaque circle of the avatar.
/// </summary>
public class DashboardProfileAvatarPixelTests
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
        if (avatarSource is not null)
        {
            typeof(DashboardViewModel)
                .GetMethod("LoadAvatarImage", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(vm, new object[] { avatarSource });
        }
        return vm;
    }

    private static (Window Window, DashboardView View, Button Profile) Show(int width, string? name = null, string? greeting = null, int height = 700, string? avatarSource = "preset:avatar_ink.png")
    {
        var model = Model(avatarSource);
        if (name is not null) model.UserName = name;
        if (greeting is not null) model.Greeting = greeting;
        var view = new DashboardView { DataContext = model };
        foreach (var text in view.GetLogicalDescendants().OfType<TextBlock>()) text.FontFamily = FontFamily.Default;
        var window = new Window { Width = width, Height = height, Content = view };
        window.Styles.Add(new StyleInclude(new Uri("avares://BMachine.UI/"))
        {
            Source = new Uri("avares://BMachine.UI/Styles/TrelloNavigation.axaml")
        });
        window.Show();
        Flush(window);
        return (window, view, view.FindControl<Button>("Part_ProfileNavButton")!);
    }

    [AvaloniaTheory]
    [InlineData(360, 268)]
    [InlineData(520, 340)]
    [InlineData(880, 480)]
    public void BatchTreesSharePanelGeometry(int width, int height)
    {
        var dir = Path.Combine(Path.GetTempPath(), "batch-layout-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "A long folder name for the compact tree"));
        File.WriteAllText(Path.Combine(dir, "sample.txt"), "fixture");
        var (window, view, _) = Show(width, height: height);
        try
        {
            var vm = (DashboardViewModel)view.DataContext!;
            vm.SelectedTabIndex = 1;
            vm.BatchVM.AddFolders(new[] { dir });
            Flush(window);
            var source = view.FindControl<TreeView>("SourceTreeView")!;
            var output = view.FindControl<TreeView>("OutputTreeView")!;
            Assert.True(source.IsEffectivelyVisible && output.IsEffectivelyVisible);
            var a = source.TranslatePoint(default, window)!.Value;
            var b = output.TranslatePoint(default, window)!.Value;
            Assert.InRange(a.Y - b.Y, -1, 1);
            Assert.InRange(source.Bounds.Width - output.Bounds.Width, -1, 1);
            Assert.InRange(source.Bounds.Height - output.Bounds.Height, -1, 1);
            if (Environment.GetEnvironmentVariable("BMACHINE_PROFILE_SHOT_DIR") is { Length: > 0 } shots)
                SavePng(CapturePixels(window, out var size), size, Path.Combine(shots, $"batch_trees_{width}.png"));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SakugaOriginalWordsAndProceduralEffectsRender()
    {
        var app = Application.Current!;
        foreach (var token in BMachine.UI.Services.ApplicationAppearance.SakugaTokens(false)) app.Resources[token.Key] = token.Value;
        app.Resources["SakugaEnabled"] = true;
        app.Resources["SakugaMotion"] = "Full";
        app.Resources["SakugaReducedMotion"] = false;
        var host = new BMachine.UI.Controls.SakugaFxHost();
        var window = new Window { Width = 480, Height = 260, Background = (IBrush)app.Resources["AppBackgroundBrush"]!, Content = host };
        window.Show();
        try
        {
            Flush(window);
            Assert.True(host.TriggerWord(new Point(240, 140), true, "don"));
            using var image = new RenderTargetBitmap(new PixelSize(480, 260));
            image.Render(window);
            if (Environment.GetEnvironmentVariable("BMACHINE_PROFILE_SHOT_DIR") is { Length: > 0 } dir)
                image.Save(Path.Combine(dir, "sakuga_original_burst.png"));
            Assert.Equal("don", host.LastWord);
            Assert.False(host.IsHitTestVisible);
        }
        finally { window.Close(); app.Resources["SakugaEnabled"] = false; }
    }

    [AvaloniaFact]
    public void TooltipsWaitAndDoNotCoverPointerTargets()
    {
        var button = new Button { Content = "AUTO" };
        var window = new Window { Width = 360, Height = 268, Content = button };
        window.Show();
        try
        {
            Flush(window);
            Assert.Equal(1400, ToolTip.GetShowDelay(button));
            Assert.Equal(-1, ToolTip.GetBetweenShowDelay(button));
            Assert.Equal(Avalonia.Controls.PlacementMode.Bottom, ToolTip.GetPlacement(button));
            var tip = new ToolTip { Content = "AUTO (buat_master.py)" };
            window.Content = tip;
            Flush(window);
            Assert.False(tip.IsHitTestVisible);
            Assert.Equal(280, tip.MaxWidth);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void CompactContextMenuOpensWithShortcutAndSubmenu()
    {
        var window = new Window { Width = 360, Height = 260, Content = new Border() };
        window.Resources.MergedDictionaries.Add(new Avalonia.Markup.Xaml.Styling.ResourceInclude(new Uri("avares://BMachine.UI/"))
        { Source = new Uri("avares://BMachine.UI/Styles/MenuItemTheme.axaml") });
        window.Show();
        try
        {
            var theme = (Avalonia.Styling.ControlTheme)window.Resources["BMachineMenuItemTheme"]!;
            var item = new MenuItem { Header = "Copy", InputGesture = new KeyGesture(Key.C, KeyModifiers.Control), Theme = theme };
            var nested = new MenuItem { Header = "Actions", Theme = theme };
            nested.Items.Add(new MenuItem { Header = "Refresh", Theme = theme });
            var menu = new ContextMenu { ItemContainerTheme = theme, ItemsSource = new[] { item, nested } };
            menu.Open((Control)window.Content!);
            Flush(window);
            Assert.True(menu.IsOpen);
            Assert.Equal(11, item.FontSize);
            Assert.True(item.Bounds.Height >= 22);
            nested.IsSubMenuOpen = true;
            Flush(window);
            Assert.True(nested.IsSubMenuOpen);
            menu.Close();
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(360, 220)]
    [InlineData(520, 340)]
    [InlineData(880, 480)]
    public void BatchDropContentFitsAndCenters(int width, int height)
    {
        var (window, view, _) = Show(width, height: height);
        try
        {
            ((DashboardViewModel)view.DataContext!).SelectedTabIndex = 1;
            Flush(window);
            var zone = view.FindControl<Border>("BatchDropZone")!;
            var content = view.FindControl<Viewbox>("BatchDropContent")!;
            Assert.True(zone.IsEffectivelyVisible);
            Assert.True(content.Bounds.Width > 0 && content.Bounds.Height > 0);
            var start = content.TranslatePoint(default, zone)!.Value;
            Assert.True(start.X >= 0 && start.Y >= 0);
            Assert.True(start.X + content.Bounds.Width <= zone.Bounds.Width + 1);
            Assert.True(start.Y + content.Bounds.Height <= zone.Bounds.Height + 1);
            Assert.InRange(start.X + content.Bounds.Width / 2 - zone.Bounds.Width / 2, -1, 1);
            Assert.InRange(start.Y + content.Bounds.Height / 2 - zone.Bounds.Height / 2, -1, 1);
            if (Environment.GetEnvironmentVariable("BMACHINE_PROFILE_SHOT_DIR") is { Length: > 0 } dir)
                SavePng(CapturePixels(window, out var size), size, Path.Combine(dir, $"batch_{width}x{height}.png"));
        }
        finally { window.Close(); }
    }

    private static void Flush(Window window)
    {
        for (var i = 0; i < 3; i++) { Avalonia.Threading.Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); }
    }

    private static void Click(Window window, Control target)
    {
        var point = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Flush(window);
    }

    private static Grid Overlay(DashboardView view) => view.FindControl<Grid>("ProfileDropdownOverlay")!;
    private static Border Surface(DashboardView view) => view.FindControl<Border>("ProfileDropdownSurface")!;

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

    private static byte[] CapturePixels(Window window, out PixelSize size)
    {
        // Compare identical pointer states, not closed idle versus open hover.
        window.MouseMove(new Point(window.ClientSize.Width - 4, window.ClientSize.Height - 4));
        Flush(window);
        size = new PixelSize((int)Math.Round(window.ClientSize.Width), (int)Math.Round(window.ClientSize.Height));
        using var rtb = new RenderTargetBitmap(size);
        rtb.Render(window);
        using var ms = new MemoryStream();
        rtb.Save(ms);
        ms.Position = 0;
        using var image = new ImageMagick.MagickImage(ms);
        using var pixels = image.GetPixelsUnsafe();
        return pixels.ToByteArray(ImageMagick.PixelMapping.BGRA);
    }

    private static void SavePng(byte[] pixels, PixelSize size, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var readSettings = new ImageMagick.MagickReadSettings
        {
            Width = (uint)size.Width,
            Height = (uint)size.Height,
            Format = ImageMagick.MagickFormat.Bgra
        };
        using var ms = new MemoryStream(pixels);
        using var image = new ImageMagick.MagickImage(ms, readSettings);
        image.Write(path);
    }

    [AvaloniaTheory]
    [InlineData(520)]
    [InlineData(640)]
    [InlineData(880)]
    [InlineData(1200)]
    public void OpenHeaderAvatarPixelsMatchClosedTrigger(int width)
    {
        var (window, view, profile) = Show(width, height: 340);
        try
        {
            var triggerFrame = Named<Border>(profile, "ProfileNavAvatarFrame");
            var closedOrigin = OriginInWindow(triggerFrame, window);
            var closedSize = triggerFrame.Bounds.Size;
            var closed = CapturePixels(window, out var size);

            Click(window, profile);
            Assert.True(Overlay(view).IsVisible);
            Flush(window);
            var open = CapturePixels(window, out _);
            Assert.Equal(size.Width * size.Height * 4, open.Length);

            var shotDir = Environment.GetEnvironmentVariable("BMACHINE_PROFILE_SHOT_DIR");
            if (!string.IsNullOrWhiteSpace(shotDir))
            {
                SavePng(closed, size, Path.Combine(shotDir, $"profile_{width}_closed.png"));
                SavePng(open, size, Path.Combine(shotDir, $"profile_{width}_open.png"));
            }

            // Compare the ENTIRE original frame, including antialiased rim and
            // corner pixels, with zero tolerance after every repeated native-layout cycle.
            for (var toggle = 0; toggle < 20; toggle++)
            {
                if (toggle > 0)
                {
                    Click(window, profile);
                    Assert.True(Overlay(view).IsVisible);
                    open = CapturePixels(window, out _);
                }
                Assert.Same(triggerFrame, Named<Border>(profile, "ProfileNavAvatarFrame"));
                Assert.True(triggerFrame.IsEffectivelyVisible);
                Assert.Equal(closedOrigin, OriginInWindow(triggerFrame, window));
                Assert.Equal(closedSize, triggerFrame.Bounds.Size);
                for (var y = (int)closedOrigin.Y; y < (int)(closedOrigin.Y + closedSize.Height); y++)
                for (var x = (int)closedOrigin.X; x < (int)(closedOrigin.X + closedSize.Width); x++)
                for (var c = 0; c < 4; c++)
                {
                    var i = (y * size.Width + x) * 4 + c;
                    Assert.True(closed[i] == open[i],
                        $"{width} cycle {toggle}: original frame pixel {x},{y} channel {c}: {closed[i]} != {open[i]}");
                }
                Click(window, profile);
                Assert.False(Overlay(view).IsVisible);
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(520, 700, "avatar")]
    [InlineData(520, 700, "fallback")]
    [InlineData(520, 340, "avatar")]
    [InlineData(640, 340, "avatar")]
    [InlineData(880, 340, "avatar")]
    [InlineData(1200, 340, "avatar")]
    [InlineData(800, 340, "fallback")]
    public void FloatingCardMarginsAndSkiaScreenshots(int width, int height, string kind)
    {
        var avatarSource = kind == "avatar" ? "preset:avatar_ink.png" : null;
        var (window, view, profile) = Show(width, height: height, avatarSource: avatarSource);
        try
        {
            var triggerFrame = Named<Border>(profile, "ProfileNavAvatarFrame");
            var closedOrigin = OriginInWindow(triggerFrame, window);
            var closedSize = triggerFrame.Bounds.Size;

            Click(window, profile);
            Assert.True(Overlay(view).IsVisible);
            Flush(window);

            var surface = Surface(view);
            var origin = OriginInWindow(surface, window);
            var rightGap = window.ClientSize.Width - (origin.X + surface.Bounds.Width);
            var bottomGap = window.ClientSize.Height - (origin.Y + surface.Bounds.Height);
            Assert.InRange(surface.Bounds.Width, 236, 248);
            Assert.True(origin.X >= 12 - 0.01, $"{width}x{height} {kind}: left margin {origin.X} < 12");
            Assert.True(origin.Y >= 12 - 0.01, $"{width}x{height} {kind}: top margin {origin.Y} < 12");
            Assert.True(rightGap >= 12 - 0.01, $"{width}x{height} {kind}: right margin {rightGap} < 12");
            Assert.True(bottomGap >= 12 - 0.01, $"{width}x{height} {kind}: bottom margin {bottomGap} < 12");

            // Avatar pixels are laid out at exactly the closed trigger position/size.
            var headerFrame = triggerFrame;
            var openOrigin = OriginInWindow(headerFrame, window);
            Assert.True(Math.Abs(openOrigin.X - closedOrigin.X) <= 0.01);
            Assert.True(Math.Abs(openOrigin.Y - closedOrigin.Y) <= 0.01);
            Assert.True(Math.Abs(headerFrame.Bounds.Width - closedSize.Width) <= 0.01);
            Assert.True(Math.Abs(headerFrame.Bounds.Height - closedSize.Height) <= 0.01);

            var pixels = CapturePixels(window, out var size);
            var shotDir = Environment.GetEnvironmentVariable("BMACHINE_PROFILE_SHOT_DIR");
            if (!string.IsNullOrWhiteSpace(shotDir))
            {
                var suffix = kind == "fallback" ? "fallback" : "avatar";
                SavePng(pixels, size, Path.Combine(shotDir, $"profile_card_{width}x{height}_{suffix}.png"));
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(520)]
    [InlineData(880)]
    public void LongNameOpenScreenshot(int width)
    {
        var (window, view, profile) = Show(width,
            "Bartholomew Alexander Wijayakusuma Pratama",
            "Good evening — welcome back to your personal workspace, ready for another productive day");
        try
        {
            Click(window, profile);
            Assert.True(Overlay(view).IsVisible);
            Flush(window);
            var shotDir = Environment.GetEnvironmentVariable("BMACHINE_PROFILE_SHOT_DIR");
            if (!string.IsNullOrWhiteSpace(shotDir))
            {
                var pixels = CapturePixels(window, out var size);
                SavePng(pixels, size, Path.Combine(shotDir, $"profile_{width}_longname_open.png"));
            }
        }
        finally { window.Close(); }
    }
}