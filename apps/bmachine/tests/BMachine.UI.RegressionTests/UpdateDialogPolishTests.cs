using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BMachine.UI.Services;
using BMachine.UI.Views.Dialogs;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class UpdateDialogPolishTests
{
    [AvaloniaFact]
    public void UpdateWarningAsksUserToSaveWorkWithoutGuaranteeingSafety()
    {
        var window = new UpdateDialogWindow();
        try
        {
            window.Show();
            var texts = window.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToArray();
            Assert.Contains(texts, t => t.Contains("Save your work"));
            Assert.DoesNotContain(texts, t => t.Contains("Your work is safe"));
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(UiDensity.Compact)]
    [InlineData(UiDensity.Normal)]
    [InlineData(UiDensity.Comfortable)]
    public void ActionControlsFollowDensityAndKeepDisabledLabelReadable(UiDensity density)
    {
        UiDensityService.Apply(density);
        var variant = Application.Current!.RequestedThemeVariant;
        Application.Current.RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark;
        AppearancePaletteService.Select("midnight");
        var window = new UpdateDialogWindow { Width = 340, DataContext = new { IsApplyingUpdate = true, UpdateActionStatus = "Menyiapkan update..." } };
        try
        {
            // Evaluate settled style colors rather than the 150ms transition's intermediate frame.
            foreach (var control in window.GetLogicalDescendants().OfType<Avalonia.Animation.Animatable>()) control.Transitions = null;
            window.Show(); window.UpdateLayout(); Dispatcher.UIThread.RunJobs();
            var apply = window.FindControl<Button>("ApplyUpdateButton")!;
            var label = apply.GetVisualDescendants().OfType<TextBlock>().Single();
            var icon = apply.GetVisualDescendants().OfType<PathIcon>().Single();
            Assert.False(apply.IsEnabled);
            Assert.Equal(apply.FontSize, label.FontSize);
            Assert.Equal(Application.Current!.Resources["DensityBtnPadding"], apply.Padding);
            Assert.Equal(Application.Current.Resources["DensityBtnHeight"], apply.Bounds.Height);
            Assert.Equal(((Avalonia.Media.ISolidColorBrush)apply.Foreground!).Color, ((Avalonia.Media.ISolidColorBrush)label.Foreground!).Color);
            Assert.Equal(((Avalonia.Media.ISolidColorBrush)apply.Foreground!).Color, ((Avalonia.Media.ISolidColorBrush)icon.Foreground!).Color);
            Assert.True(apply.Opacity >= 0.7, $"Disabled action opacity {apply.Opacity} makes the label too faint");
            foreach (var action in window.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("updateAction")))
            {
                var rect = InWindow(action, window);
                Assert.True(rect.Right <= window.Bounds.Width - 1, $"Action overflow: {rect}");
                Assert.True(rect.Bottom <= window.Bounds.Height - 1);
            }
            var foreground = ((Avalonia.Media.ISolidColorBrush)label.Foreground!).Color;
            var background = ((Avalonia.Media.ISolidColorBrush)apply.Background!).Color;
            var surface = ((Avalonia.Media.ISolidColorBrush)((Border)window.Content!).Background!).Color;
            static Avalonia.Media.Color Blend(Avalonia.Media.Color c, Avalonia.Media.Color s, double a) =>
                Avalonia.Media.Color.FromRgb((byte)(c.R*a+s.R*(1-a)), (byte)(c.G*a+s.G*(1-a)), (byte)(c.B*a+s.B*(1-a)));
            Assert.True(AppearancePaletteService.Contrast(Blend(foreground,surface,apply.Opacity), Blend(background,surface,apply.Opacity)) >= 4.5);
        }
        finally { window.Close(); UiDensityService.Apply(UiDensity.Normal); AppearancePaletteService.Select("classic"); Application.Current!.RequestedThemeVariant = variant; }
    }

    [AvaloniaFact]
    public void LongNotesScrollWhileFullWidthStatusAndCenteredActionsStayVisible()
    {
        var note = string.Join(" ", Enumerable.Repeat("Catatan rilis panjang tetap lengkap", 35));
        var status = string.Join(" ", Enumerable.Repeat("Menyiapkan pembaruan komponen", 10));
        var window = new UpdateDialogWindow { Width = 340, DataContext = new {
            IsApplyingUpdate = true, UpdateActionStatus = status,
            UpdateNoteItems = new[] {
                new BMachine.UI.Models.UpdateNoteItem { IsHeader = true, Text = "v15.25.5" },
                new BMachine.UI.Models.UpdateNoteItem { Rest = note }
            }
        } };
        try
        {
            window.Show(); window.UpdateLayout(); Dispatcher.UIThread.RunJobs();
            var scroll = window.GetVisualDescendants().OfType<ScrollViewer>().First();
            var text = window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Inlines?.OfType<Avalonia.Controls.Documents.Run>().Any(r => r.Text == note) == true);
            Assert.True(text.Bounds.Width <= scroll.Viewport.Width);
            Assert.True(text.Bounds.Height > 40);
            var statusText = window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == status);
            Assert.True(Math.Abs(statusText.Bounds.Width - scroll.Bounds.Width) <= 1, $"Status overflow: {statusText.Bounds}");
            Assert.True(statusText.Bounds.Height > 40);
            var headerCopies = window.GetVisualDescendants().OfType<TextBlock>().Count(t => t.IsEffectivelyVisible &&
                (t.Text == "v15.25.5" || t.Inlines?.OfType<Avalonia.Controls.Documents.Run>().Any(r => r.Text == "v15.25.5") == true));
            Assert.Equal(1, headerCopies);
            Assert.True(scroll.Extent.Height > scroll.Viewport.Height);
            scroll.Offset = new Vector(0, scroll.Extent.Height);
            window.UpdateLayout(); Dispatcher.UIThread.RunJobs();
            Assert.True(scroll.Offset.Y > 0);
            var statusRect = InWindow(statusText, window);
            var progressRect = InWindow(window.GetVisualDescendants().OfType<ProgressBar>().Single(), window);
            var footer = InWindow(window.FindControl<WrapPanel>("UpdateActions")!, window);
            Assert.True(statusRect.Top >= InWindow(scroll, window).Bottom);
            Assert.True(progressRect.Top >= statusRect.Bottom);
            // Long status is independently scrollable; its off-viewport layout must not
            // push the fixed action row out of a short window.
            var statusScroll = window.FindControl<ScrollViewer>("UpdateStatusScroll")!;
            Assert.True(footer.Top >= InWindow(statusScroll, window).Bottom);
            statusScroll.ScrollToEnd(); window.UpdateLayout(); Dispatcher.UIThread.RunJobs();
            Assert.True(statusScroll.Offset.Y > 0);
            Assert.True(InWindow(window.GetVisualDescendants().OfType<ProgressBar>().Single(), window).Bottom <= InWindow(statusScroll, window).Bottom + 1);
            Assert.InRange(Math.Abs((footer.Left + footer.Right) / 2 - window.Bounds.Width / 2), 0, 1);
            foreach (var action in window.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("updateAction")))
                Assert.True(InWindow(action, window).Bottom <= window.Bounds.Height);
        }
        finally { window.Close(); }
    }

    private static Rect InWindow(Control control, Window window) =>
        new(control.TranslatePoint(default, window)!.Value, control.Bounds.Size);

    [AvaloniaTheory]
    [InlineData(UiDensity.Compact)]
    [InlineData(UiDensity.Normal)]
    [InlineData(UiDensity.Comfortable)]
    public void CloseTargetIsInsideWindowAndSeparatedFromHeader(UiDensity density)
    {
        UiDensityService.Apply(density);
        var window = new UpdateDialogWindow { Width = 340 };
        try
        {
            window.Show();
            window.UpdateLayout();
            var close = window.FindControl<Button>("CloseButton")!;
            var rect = InWindow(close, window);
            Assert.True(rect.Top >= 1, $"Close target outside window: {rect}");
            Assert.True(rect.Right <= window.Bounds.Width - 1);
            Assert.Equal(32, rect.Width);
            Assert.Equal(32, rect.Height);
            Assert.Equal(new Thickness(0), close.Padding);
            Assert.Contains("WindowClose", close.Classes);
            var title = window.FindControl<TextBlock>("UpdateDialogTitle")!;
            Assert.False(rect.Intersects(InWindow(title, window)));
            var icon = close.GetVisualDescendants().OfType<PathIcon>().Single();
            Assert.True(rect.Contains(InWindow(icon, window)));
            close.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.False(window.IsVisible);
        }
        finally { window.Close(); UiDensityService.Apply(UiDensity.Normal); }
    }
}