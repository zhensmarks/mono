using System.Xml.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.RegressionTests;

public sealed class AvatarSelectionDialogRegressionTests
{
    [AvaloniaFact]
    public void DialogHasCompactResizableGeometryAndFooterFitsAtMinimumSize()
    {
        var window = new AvatarSelectionWindow { DataContext = new AvatarSelectionViewModel() };
        try
        {
            Assert.Equal(620, window.Width);
            Assert.Equal(480, window.Height);
            Assert.Equal(400, window.MinWidth);
            Assert.Equal(320, window.MinHeight);
            Assert.True(window.CanResize);

            window.Show();
            window.Width = window.MinWidth;
            window.Height = window.MinHeight;
            window.UpdateLayout();

            Assert.NotNull(window.FindControl<Border>("DragHeader"));
            Assert.NotNull(window.FindControl<ScrollViewer>("PresetScroll"));
            Assert.NotNull(window.FindControl<Control>("PreviewPanel"));
            var footer = window.FindControl<Control>("DialogFooter");
            Assert.NotNull(footer);
            Assert.True(footer.IsEffectivelyVisible);
            Assert.True(footer.Bounds.Height > 0);
            Assert.True(footer.Bounds.Bottom <= window.Bounds.Height + 1);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(400, 320, 112, 64)]
    [InlineData(620, 480, 176, 80)]
    [InlineData(800, 480, 176, 80)]
    public void GalleryHasResponsiveHeroAndAllActionsFit(int width, int height, int heroSize, int tileSize)
    {
        var vm = new AvatarSelectionViewModel();
        var window = new AvatarSelectionWindow { DataContext = vm, Width = width, Height = height };
        try
        {
            window.Show();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs(); window.UpdateLayout();
            Assert.Equal(heroSize, window.FindControl<Border>("HeroPortrait")!.Bounds.Width);
            var tile = window.GetVisualDescendants().OfType<Button>().First(b => b.Classes.Contains("AvatarItem"));
            Assert.Equal(tileSize, tile.Bounds.Width);
            var footer = window.FindControl<Border>("DialogFooter")!;
            var footerTop = footer.TranslatePoint(default, window)!.Value.Y;
            var upload = window.FindControl<Button>("UploadButton")!;
            Assert.True(upload.TranslatePoint(new Point(0, upload.Bounds.Height), window)!.Value.Y <= footerTop - 8);
            Assert.Equal("33", window.FindControl<TextBlock>("PortraitCount")!.Text);
            Assert.True(window.FindControl<Border>("ScrollThumb")!.Bounds.Height >= 24);
            foreach (var name in new[] { "UploadButton", "CancelButton", "SaveButton" })
            {
                var control = window.FindControl<Button>(name)!;
                var point = control.TranslatePoint(default, window)!.Value;
                Assert.InRange(point.X, 0, width - control.Bounds.Width);
                Assert.InRange(point.Y, 0, height - control.Bounds.Height);
                Assert.True(control.Bounds.Height >= 32);
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SaveAndCancelButtonsUseRealCommandsAndInitialPreviewDoesNotCommit()
    {
        var vm = new AvatarSelectionViewModel();
        Assert.NotNull(vm.PreviewImage);
        Assert.Equal("", vm.SelectedSource);
        var saved = new List<string>(); var cancels = 0;
        vm.OnAvatarSelected += saved.Add; vm.OnCancel += () => cancels++;
        var window = new AvatarSelectionWindow { DataContext = vm };
        try
        {
            window.Show(); window.UpdateLayout();
            void Click(Button button)
            {
                var p = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
                window.MouseDown(p, MouseButton.Left); window.MouseUp(p, MouseButton.Left);
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            }
            Click(window.FindControl<Button>("SaveButton")!);
            Assert.Empty(saved);
            vm.SelectAvatarCommand.Execute(vm.Presets[2]);
            Click(window.FindControl<Button>("SaveButton")!);
            Assert.Equal(new[] { vm.Presets[2].Source }, saved);
            Assert.Equal("Portrait 02", window.FindControl<TextBlock>("PreviewTitle")!.Text);
            Click(window.FindControl<Button>("CancelButton")!);
            Assert.False(window.IsVisible); Assert.Equal(1, cancels); Assert.Single(saved);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void PresetSelectionIsObservableExclusiveAndTooltipsAreCursorSafe()
    {
        var vm = new AvatarSelectionViewModel();
        var window = new AvatarSelectionWindow { DataContext = vm };
        try
        {
            window.Show();
            window.UpdateLayout();
            Assert.Equal(33, vm.Presets.Count);
            var buttons = window.GetVisualDescendants().OfType<Button>()
                .Where(b => b.Classes.Contains("AvatarItem")).ToArray();
            Assert.Equal(33, buttons.Length);
            vm.SelectAvatarCommand.Execute(vm.Presets[0]);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Assert.True(vm.Presets[0].IsSelected);
            Assert.Contains("selected", buttons[0].Classes);
            vm.SelectAvatarCommand.Execute(vm.Presets[1]);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Assert.False(vm.Presets[0].IsSelected);
            Assert.True(vm.Presets[1].IsSelected);
            Assert.DoesNotContain("selected", buttons[0].Classes);
            Assert.Contains("selected", buttons[1].Classes);
            Assert.Equal(Avalonia.Controls.PlacementMode.Bottom, ToolTip.GetPlacement(buttons[1]));
            Assert.True(ToolTip.GetShowDelay(buttons[1]) >= 800);
            Assert.True(ToolTip.GetVerticalOffset(buttons[1]) >= 8);
            Assert.True(ToolTip.GetHorizontalOffset(buttons[1]) >= 8);
            var tip = Assert.IsType<ToolTip>(ToolTip.GetTip(buttons[1]));
            Assert.False(tip.IsHitTestVisible);
            Assert.False(tip.Focusable);
            Assert.DoesNotContain("preset:", Assert.IsType<TextBlock>(tip.Content).Text!);
            Assert.All(window.GetVisualDescendants().OfType<Button>()
                .Where(b => b.Content is string), b => Assert.Null(ToolTip.GetTip(b)));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void HoverMovesBetweenTilesAndOpenTooltipDoesNotBlockSelection()
    {
        var vm = new AvatarSelectionViewModel();
        var window = new AvatarSelectionWindow { DataContext = vm };
        try
        {
            window.Show(); window.UpdateLayout();
            var buttons = window.GetVisualDescendants().OfType<Button>()
                .Where(b => b.Classes.Contains("AvatarItem")).ToArray();
            Point Center(Button button) => button.TranslatePoint(
                new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
            window.MouseMove(Center(buttons[0]));
            Assert.True(buttons[0].IsPointerOver);
            Assert.False(ToolTip.GetIsOpen(buttons[0]));
            window.MouseMove(Center(buttons[1]));
            Assert.False(buttons[0].IsPointerOver);
            Assert.True(buttons[1].IsPointerOver);
            ToolTip.SetIsOpen(buttons[1], true);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs(); window.UpdateLayout();
            var tip = Assert.IsType<ToolTip>(ToolTip.GetTip(buttons[1]));
            Assert.True(tip.IsVisible);
            Assert.False(tip.IsHitTestVisible);
            var targetBottom = buttons[1].PointToScreen(new Point(0, buttons[1].Bounds.Height));
            var tipTop = tip.PointToScreen(default);
            Assert.True(tipTop.Y >= targetBottom.Y + 7);
            window.MouseDown(Center(buttons[1]), MouseButton.Left);
            window.MouseUp(Center(buttons[1]), MouseButton.Left);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Assert.Same(vm.Presets[1], vm.SelectedAvatar);
            Assert.True(vm.Presets[1].IsSelected);
            window.MouseMove(new Point(8, 8));
            Assert.False(buttons[1].IsPointerOver);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void MinimumSizeScrollReachesLastAvatarWithoutMovingFooter()
    {
        var vm = new AvatarSelectionViewModel();
        var window = new AvatarSelectionWindow { DataContext = vm };
        try
        {
            window.Show();
            window.Width = window.MinWidth;
            window.Height = window.MinHeight;
            window.UpdateLayout();
            var scroll = window.FindControl<ScrollViewer>("PresetScroll")!;
            Assert.False(scroll.AllowAutoHide);
            Assert.True(scroll.Extent.Height > scroll.Viewport.Height);
            var footer = window.FindControl<Border>("DialogFooter")!;
            Avalonia.Threading.Dispatcher.UIThread.RunJobs(); window.UpdateLayout();
            var before = footer.Bounds;
            scroll.ScrollToEnd();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs(); window.UpdateLayout();
            scroll.ScrollToEnd();
            window.UpdateLayout();
            Assert.True(scroll.Offset.Y > 0);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs(); window.UpdateLayout();
            Assert.True(window.FindControl<TextBlock>("ScrollCue")!.Text == "All portraits explored", $"offset={scroll.Offset} viewport={scroll.Viewport} extent={scroll.Extent}");
            Assert.True(window.FindControl<Border>("ScrollThumb")!.Margin.Top > 0);
            Assert.Equal(before, footer.Bounds);
            var last = window.GetVisualDescendants().OfType<Button>()
                .Single(b => ReferenceEquals(b.DataContext, vm.Presets.Last()));
            var p = last.TranslatePoint(new Point(0, 0), scroll)!.Value;
            Assert.InRange(p.Y, 0, scroll.Viewport.Height);
            Assert.True(p.Y + last.Bounds.Height <= scroll.Viewport.Height + 1);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void EscapeClosesDialogWithoutSaving()
    {
        var vm = new AvatarSelectionViewModel();
        var saveCount = 0;
        vm.OnAvatarSelected += _ => saveCount++;
        var window = new AvatarSelectionWindow { DataContext = vm };
        try
        {
            window.Show();
            window.KeyPress(Key.Escape, RawInputModifiers.None);
            Assert.False(window.IsVisible);
            Assert.Equal(0, saveCount);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void ExplicitCloseButtonClosesDialogWithoutSaving()
    {
        var vm = new AvatarSelectionViewModel();
        var saveCount = 0;
        vm.OnAvatarSelected += _ => saveCount++;
        var window = new AvatarSelectionWindow { DataContext = vm };
        try
        {
            window.Show();
            var close = window.FindControl<Button>("CloseButton");
            Assert.NotNull(close);
            close.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.False(window.IsVisible);
            Assert.Equal(0, saveCount);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void SelectingSyntheticPresetUpdatesPreviewAndSourceAndConfirmRaisesOnce()
    {
        var vm = new AvatarSelectionViewModel();
        var item = new AvatarSelectionViewModel.AvatarItem
        {
            Source = "preset:synthetic.png",
            Image = CreateTestBitmap()
        };
        vm.Presets.Clear();
        vm.Presets.Add(item);

        var selectedSources = new List<string>();
        vm.OnAvatarSelected += selectedSources.Add;

        vm.SelectAvatarCommand.Execute(item);
        Assert.Same(item, vm.SelectedAvatar);
        Assert.Same(item.Image, vm.PreviewImage);
        Assert.Equal(item.Source, vm.SelectedSource);

        vm.ConfirmCommand.Execute(null);
        Assert.Single(selectedSources);
        Assert.Equal(item.Source, selectedSources[0]);
    }

    [Fact]
    public void CancelRaisesCancelOnlyAndDoesNotSave()
    {
        var vm = new AvatarSelectionViewModel();
        var saveCount = 0;
        var cancelCount = 0;
        vm.OnAvatarSelected += _ => saveCount++;
        vm.OnCancel += () => cancelCount++;

        vm.CancelCommand.Execute(null);

        Assert.Equal(0, saveCount);
        Assert.Equal(1, cancelCount);
    }

    [AvaloniaFact]
    public async Task CustomUploadUsesTemporaryImageAndBecomesSelectedSource()
    {
        var path = Path.Combine(Path.GetTempPath(), $"avatar-regression-{Guid.NewGuid():N}.png");
        await File.WriteAllBytesAsync(path, Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII="));
        try
        {
            var vm = new AvatarSelectionViewModel
            {
                PickCustomImageFunc = () => Task.FromResult<string?>(path)
            };

            vm.SelectAvatarCommand.Execute(vm.Presets[0]);
            await vm.UploadPhotoCommand.ExecuteAsync(null);
            Assert.False(vm.Presets[0].IsSelected);

            Assert.StartsWith("custom:", vm.SelectedSource);
            Assert.Equal($"custom:{path}", vm.SelectedSource);
            Assert.NotNull(vm.PreviewImage);
            Assert.Null(vm.SelectedAvatar);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [AvaloniaFact]
    public async Task CancelledAndMissingUploadPreserveExistingSelection()
    {
        var vm = new AvatarSelectionViewModel();
        vm.SelectAvatarCommand.Execute(vm.Presets[1]);
        var preview = vm.PreviewImage; var source = vm.SelectedSource;
        vm.PickCustomImageFunc = () => Task.FromResult<string?>(null);
        await vm.UploadPhotoCommand.ExecuteAsync(null);
        Assert.Equal(source, vm.SelectedSource); Assert.Same(preview, vm.PreviewImage);
        var path = Path.Combine(Path.GetTempPath(), $"avatar-invalid-{Guid.NewGuid():N}.png");
        try
        {
            // A dismissed picker or stale path must not clear the prior portrait.
            vm.PickCustomImageFunc = () => Task.FromResult<string?>(path);
            await vm.UploadPhotoCommand.ExecuteAsync(null);
            Assert.Equal(source, vm.SelectedSource); Assert.Same(preview, vm.PreviewImage);
            Assert.Same(vm.Presets[1], vm.SelectedAvatar); Assert.True(vm.Presets[1].IsSelected);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void HeaderMarkupKeepsCloseButtonOutsideDragSurface()
    {
        var xml = LoadView("AvatarSelectionWindow.axaml");
        var header = xml.Descendants().Single(e => (string?)e.Attribute("Name") == "DragHeader");
        Assert.Equal("OnHeaderPointerPressed", (string?)header.Attribute("PointerPressed"));
        Assert.DoesNotContain(header.Descendants(), e => e.Name.LocalName == "Button");
        Assert.Contains(xml.Descendants(), e => (string?)e.Attribute("Name") == "CloseButton" && e.Name.LocalName == "Button");
        Assert.Contains(xml.Descendants(), e => (string?)e.Attribute("Name") == "CloseButton" && (string?)e.Attribute("Click") == "OnCancelClick");
    }

    private static Bitmap CreateTestBitmap()
    {
        return new Bitmap(new MemoryStream(Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=")));
    }

    private static XDocument LoadView(string file)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            var path = Path.Combine(dir.FullName, "apps/bmachine/src/BMachine.UI/Views", file);
            if (File.Exists(path)) return XDocument.Load(path);
        }
        // Isolated artifact outputs need an explicit source root for markup assertions.
        var root = Environment.GetEnvironmentVariable("BMACHINE_SOURCE_ROOT");
        if (!string.IsNullOrEmpty(root))
            return XDocument.Load(Path.Combine(root, "src/BMachine.UI/Views", file));
        throw new FileNotFoundException(file);
    }
}
