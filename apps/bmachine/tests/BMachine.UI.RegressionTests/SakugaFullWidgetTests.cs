using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using BMachine.UI.Controls;
using BMachine.UI.Services;
using CommunityToolkit.Mvvm.Input;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class SakugaFullWidgetTests
{
    [AvaloniaTheory]
    [InlineData(160, 100)]
    [InlineData(240, 140)]
    [InlineData(4, 4)]
    public void MangaBackdropRecordsVectorGeometryAtNarrowSizes(int width, int height)
    {
        var backdrop = new SakugaWidgetBackdrop { Ink = Brushes.Black, Accent = Brushes.Magenta };
        backdrop.Arrange(new Rect(0, 0, width, height));
        var drawing = new DrawingGroup();
        using (var context = drawing.Open()) backdrop.Render(context);
        Assert.NotEmpty(drawing.Children);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void InkTokensDoNotEnableMangaSurface(bool light)
    {
        var widget = new StatWidget { Width = 160, Height = 120, Value = "42" };
        var window = new Window { Content = widget, Width = 300, Height = 200 };
        foreach (var token in ApplicationAppearance.InkTokens(light)) window.Resources[token.Key] = token.Value;
        window.Resources["SakugaEnabled"] = false;
        window.Show();
        try
        {
            SettingsSidebarResizeTests.Flush(window);
            var border = widget.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PART_Border");
            border.Transitions = null;
            Assert.Equal(0, ((ISolidColorBrush)border.Background!).Color.A);
            Assert.Equal(0, border.BoxShadow.Count);
            Assert.Equal(new Thickness(1), border.BorderThickness);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false, 160)]
    [InlineData(true, 160)]
    [InlineData(false, 240)]
    [InlineData(true, 240)]
    public void EnabledWidgetUsesMangaSurfaceAndRestoresDefaultLive(bool light, int width)
    {
        int clicks = 0;
        var widget = new StatWidget { Label = "LONG EDITING LABEL", Value = "42", Suffix = "FILES",
            Width = width, Height = 140, DisplayMode = StatDisplayMode.Bar, Command = new RelayCommand(() => clicks++) };
        var window = new Window { Width = 400, Height = 240, Content = widget,
            RequestedThemeVariant = light ? ThemeVariant.Light : ThemeVariant.Dark };
        foreach (var token in ApplicationAppearance.SakugaTokens(light)) window.Resources[token.Key] = token.Value;
        window.Resources["SakugaEnabled"] = false;
        window.Show();
        try
        {
            SettingsSidebarResizeTests.Flush(window);
            var button = widget.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("StatBtn"));
            var border = button.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PART_Border");
            border.Transitions = null;
            var value = widget.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "PART_BarValue");
            Assert.Equal(0, ((ISolidColorBrush)border.Background!).Color.A);
            Assert.Equal(0, border.BoxShadow.Count);
            window.Resources["SakugaEnabled"] = true;
            SettingsSidebarResizeTests.Flush(window);
            Assert.Equal(((ISolidColorBrush)window.Resources["SakugaWidgetSurface"]!).Color, ((ISolidColorBrush)border.Background!).Color);
            Assert.Equal(new Thickness(2), border.BorderThickness);
            Assert.Equal(((ISolidColorBrush)window.Resources["SakugaInkBrush"]!).Color, ((ISolidColorBrush)border.BorderBrush!).Color);
            Assert.Equal((BoxShadows)window.Resources["SakugaWidgetShadow"]!, border.BoxShadow);
            Assert.Equal(FontWeight.Black, value.FontWeight);
            Assert.False(widget.GetVisualDescendants().OfType<WidgetDecoration>().Single().IsVisible);
            Assert.Contains(widget.GetVisualDescendants(), v => v.GetType().Name == "SakugaWidgetBackdrop" && v.IsVisible && v is Control { IsHitTestVisible: false });
            Assert.True(value.Bounds.Width > 0);
            Assert.True(value.TranslatePoint(default, widget)!.Value.X + value.Bounds.Width <= width);
            var p = button.TranslatePoint(new Point(35, 60), window)!.Value;
            window.MouseMove(p); window.MouseDown(p, MouseButton.Left); window.MouseUp(p, MouseButton.Left);
            Assert.Equal(1, clicks);
            button.Focus(NavigationMethod.Tab);
            SettingsSidebarResizeTests.Flush(window);
            Assert.Equal(new Thickness(2), border.BorderThickness);
            window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None);
            Assert.Equal(2, clicks);
            window.Resources["SakugaEnabled"] = false;
            SettingsSidebarResizeTests.Flush(window);
            Assert.Equal(0, ((ISolidColorBrush)border.Background!).Color.A);
            Assert.Equal(0, border.BoxShadow.Count);
            Assert.Equal(FontWeight.Bold, value.FontWeight);
            Assert.True(widget.GetVisualDescendants().OfType<WidgetDecoration>().Single().IsVisible);
            Assert.DoesNotContain(widget.GetVisualDescendants(), v => v.GetType().Name == "SakugaWidgetBackdrop" && v.IsVisible);
        }
        finally { window.Close(); }
    }
}
