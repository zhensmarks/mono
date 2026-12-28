using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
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
public class SakugaWidgetTests
{
    [AvaloniaTheory]
    [InlineData(650, false)] [InlineData(1200, false)]
    [InlineData(650, true)] [InlineData(1200, true)]
    public void WidgetHasPersistentOutlineAndTransparentPointerAndKeyboardStates(int width, bool light)
    {
        int main = 0, detach = 0;
        var widget = new StatWidget { Label = "EDITING", Value = "42", Width = 240, Height = 140,
            Color = Brushes.Magenta, Command = new RelayCommand(() => main++), WindowCommand = new RelayCommand(() => detach++) };
        var window = new Window { Width = width, Height = 400, Content = widget,
            RequestedThemeVariant = light ? ThemeVariant.Light : ThemeVariant.Dark };
        foreach (var token in ApplicationAppearance.SakugaTokens(light)) window.Resources[token.Key] = token.Value;
        window.Show();
        try
        {
            SettingsSidebarResizeTests.Flush(window);
            var button = widget.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("StatBtn"));
            var border = button.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PART_Border");
            // Test settled template states, independently of animation-clock timing.
            border.Transitions = null;
            void Transparent()
            {
                Assert.Equal(0, ((ISolidColorBrush)border.Background!).Color.A);
                Assert.Equal(0, border.BoxShadow.Count);
            }
            void Line(IBrush expected, double thickness)
            {
                Assert.Equal(new Thickness(thickness), border.BorderThickness);
                Assert.Equal(((ISolidColorBrush)expected).Color, ((ISolidColorBrush)border.BorderBrush!).Color);
                Transparent();
            }
            Line((IBrush)window.Resources["SeparatorBrush"]!, 1);
            window.Resources["SeparatorBrush"] = Brushes.Green;
            SettingsSidebarResizeTests.Flush(window); Line(Brushes.Green, 1);
            var p = button.TranslatePoint(new Point(35, 60), window)!.Value;
            window.MouseMove(p); SettingsSidebarResizeTests.Flush(window); Line(widget.Color, 1);
            window.MouseDown(p, MouseButton.Left); SettingsSidebarResizeTests.Flush(window); Transparent();
            window.MouseUp(p, MouseButton.Left); Assert.Equal(1, main);
            window.MouseMove(new Point(1, 1));
            button.Focus(NavigationMethod.Tab); SettingsSidebarResizeTests.Flush(window);
            Line((IBrush)window.Resources["BorderFocusBrush"]!, 2);
            window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None); window.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None); Assert.Equal(2, main);
            var open = widget.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("statWindowBtn"));
            var detachSurface = open.GetVisualDescendants().OfType<ContentPresenter>().First();
            void DetachTransparent()
            {
                Assert.Equal(0, ((ISolidColorBrush)detachSurface.Background!).Color.A);
                Assert.Equal(0, open.GetVisualDescendants().OfType<Border>().Sum(b => b.BoxShadow.Count));
            }
            DetachTransparent();
            var detachPoint = open.TranslatePoint(new Point(10, 10), window)!.Value;
            window.MouseMove(detachPoint); SettingsSidebarResizeTests.Flush(window); DetachTransparent();
            window.MouseDown(detachPoint, MouseButton.Left); SettingsSidebarResizeTests.Flush(window); DetachTransparent();
            window.MouseUp(detachPoint, MouseButton.Left); Assert.Equal(1, detach); Assert.Equal(2, main);
            open.Focus(NavigationMethod.Tab); SettingsSidebarResizeTests.Flush(window); DetachTransparent();
            Assert.Equal(new Thickness(2), detachSurface.BorderThickness);
            window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None); window.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None);
            Assert.Equal(2, detach); Assert.Equal(2, main);
            Line(Brushes.Green, 1);
            Assert.Contains(widget.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "42");
        }
        finally { window.Close(); }
    }
}
