using System;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using BMachine.UI.Services;
using BMachine.UI.ViewModels;

namespace BMachine.UI.Views;

public partial class AvatarSelectionWindow : Window
{
    public AvatarSelectionWindow()
    {
        InitializeComponent();
        SizeChanged += (_, _) => UpdateGalleryLayout();
        var scroll = this.FindControl<ScrollViewer>("PresetScroll")!;
        scroll.PropertyChanged += (_, e) =>
        {
            if (e.Property == ScrollViewer.OffsetProperty || e.Property == ScrollViewer.ExtentProperty || e.Property == ScrollViewer.ViewportProperty)
                OnGalleryScrollChanged(scroll, null!);
        };
        scroll.LayoutUpdated += (_, _) => OnGalleryScrollChanged(scroll, null!);
    }

    private void UpdateGalleryLayout()
    {
        var compact = Bounds.Width < 520 || Bounds.Height < 380;
        var hero = this.FindControl<Border>("HeroPortrait")!;
        hero.Width = hero.Height = compact ? 112 : 176;
        this.FindControl<Grid>("GalleryBody")!.ColumnDefinitions = new ColumnDefinitions(compact ? "112,12,*" : "176,20,*");
        Resources["AvatarTileSize"] = compact ? 64d : 80d;
        this.FindControl<TextBlock>("HeaderSubtitle")!.IsVisible = !compact;
        this.FindControl<TextBlock>("PreviewCaption")!.IsVisible = !compact;
    }

    private void OnGalleryScrollChanged(object? sender, ScrollChangedEventArgs e)
    {
        var scroll = this.FindControl<ScrollViewer>("PresetScroll")!;
        var track = this.FindControl<Border>("ScrollTrack")!;
        var thumb = this.FindControl<Border>("ScrollThumb")!;
        var height = Math.Max(0, track.Bounds.Height);
        var thumbHeight = Math.Min(height, Math.Max(24, height * scroll.Viewport.Height / Math.Max(1, scroll.Extent.Height)));
        thumb.Height = thumbHeight;
        thumb.Margin = new Avalonia.Thickness(0, (height - thumbHeight) * scroll.Offset.Y / Math.Max(1, scroll.Extent.Height - scroll.Viewport.Height), 0, 0);
        this.FindControl<TextBlock>("ScrollCue")!.Text = scroll.Offset.Y + scroll.Viewport.Height >= scroll.Extent.Height - 1
            ? LocalizationRuntime.Current?.GetString("avatar.cue.allExplored", "All portraits explored") ?? "All portraits explored"
            : LocalizationRuntime.Current?.GetString("avatar.cue.scroll", "Scroll to explore ↓") ?? "Scroll to explore ↓";
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        CompactDialogSizing.FitToScreen(this);
    }

    private void OnHeaderPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            BeginMoveDrag(e);
            e.Handled = true;
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.Key == Key.Escape)
        {
            CancelAndClose();
            e.Handled = true;
        }
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e) => CancelAndClose();

    private void CancelAndClose()
    {
        if (DataContext is AvatarSelectionViewModel vm)
            vm.CancelCommand.Execute(null);
        if (IsVisible)
            Close();
    }
}
