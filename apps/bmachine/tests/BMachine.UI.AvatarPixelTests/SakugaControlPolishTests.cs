using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BMachine.UI.Models;
using BMachine.UI.RegressionTests;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.AvatarPixelTests;

public class SakugaControlPolishTests
{
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NativeKatanaPopupAndCardActionsUseMatchingPaperAndInk(bool light)
    {
        var theme = await TestLicensedSakuga.CreateThemeAsync();
        theme.SetTheme(light ? BMachine.SDK.ThemeVariantType.Light : BMachine.SDK.ThemeVariantType.Dark);
        await theme.SetApplicationStyleAsync("Sakuga", false);
        Application.Current!.Resources["SakugaMotion"] = "Off";
        Application.Current.Resources["BoolToColorConverter"] = new BMachine.UI.Converters.BoolToColorConverter();
        var vm = new EditingCardListViewModel(new FakeDatabase()) {
            SelectedCard = new TrelloCard { Id = "synthetic", Name = "Synthetic detail" },
            IsDetailPanelOpen = true
        };
        var detail = new CardDetailPanelHost { DataContext = vm };
        var combo = new ComboBox { ItemsSource = new[] { "Flash", "Pro", "Ultra" }, SelectedIndex = 0, Width = 180 };
        var on = new ToggleButton { Classes = { "Switch" }, IsChecked = true };
        var off = new ToggleButton { Classes = { "Switch" }, IsChecked = false };
        var panel = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), Children = { new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 18, Margin = new Thickness(12), Children = { combo, on, off } }, detail } };
        Grid.SetRow(detail, 1);
        var window = new Window { Width = 520, Height = 420, Content = panel };
        var semi = new StyleInclude(new Uri("avares://BMachine.UI/")) { Source = new Uri("avares://Semi.Avalonia/Themes/Index.axaml") };
        var faces = new StyleInclude(new Uri("avares://BMachine.UI/")) { Source = new Uri("avares://BMachine.UI/Styles/SakugaControls.axaml") };
        Application.Current.Styles.Add(semi);
        Application.Current.Styles.Add(faces);
        try
        {
            window.Show(); Flush(window);
            var split = detail.FindControl<Border>("Part_CommentActionFrame")!;
            foreach (string name in new[] { "Part_ChecklistAction", "Part_MoveAction" })
            {
                var button = detail.FindControl<Button>(name)!;
                var face = button.GetVisualDescendants().OfType<ContentPresenter>().Single(c => c.Name == "PART_ContentPresenter");
                Assert.Equal(split.Height, button.Height);
                Assert.Equal(split.CornerRadius, face.CornerRadius);
                Assert.Equal(split.BorderThickness, face.BorderThickness);
                Assert.Equal(((ISolidColorBrush)split.BorderBrush!).Color, ((ISolidColorBrush)face.BorderBrush!).Color);
                Assert.Equal(((ISolidColorBrush)split.Background!).Color, ((ISolidColorBrush)face.Background!).Color);
            }
            Save(window, light ? "polish-light" : "polish-dark");
            combo.Focus(); window.KeyPressQwerty(PhysicalKey.F4, RawInputModifiers.None); Flush(window);
            Assert.True(combo.IsDropDownOpen);
            var popup = combo.GetVisualDescendants().OfType<Popup>().Single(x => x.Name == "PART_Popup");
            var sheet = Assert.IsType<Border>(popup.Child);
            Assert.Equal(new Thickness(2), sheet.BorderThickness);
            Assert.Equal(new CornerRadius(8), sheet.CornerRadius);
            Assert.Equal(((ISolidColorBrush)combo.FindResource("SakugaPaperBrush")!).Color, ((ISolidColorBrush)sheet.Background!).Color);
            Assert.Contains(sheet.GetVisualDescendants().OfType<ContentPresenter>(), row =>
                row.Name == "PART_ContentPresenter" && row.BorderThickness == new Thickness(0, 0, 0, 1));
            using (var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(PixelSize.FromSize(sheet.Bounds.Size, 1)))
            {
                bitmap.Render(sheet);
                if (Environment.GetEnvironmentVariable("BMACHINE_POLISH_SHOTS") is { } dir)
                    bitmap.Save(Path.Combine(dir, light ? "katana-light.png" : "katana-dark.png"));
            }
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Assert.False(combo.IsDropDownOpen);
            Assert.Equal("Flash", combo.SelectedItem);
        }
        finally
        {
            window.Close();
            Application.Current.Styles.Remove(faces);
            Application.Current.Styles.Remove(semi);
            await theme.SetApplicationStyleAsync("Default", false);
        }
    }

    private static void Flush(Window w) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); Dispatcher.UIThread.RunJobs(); }
    private static void Save(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("BMACHINE_POLISH_SHOTS") is not { } dir) return;
        Directory.CreateDirectory(dir);
        using var image = window.CaptureRenderedFrame();
        Assert.NotNull(image);
        image.Save(Path.Combine(dir, name + ".png"));
    }
}
