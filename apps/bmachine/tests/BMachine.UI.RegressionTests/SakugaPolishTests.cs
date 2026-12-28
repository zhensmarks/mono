using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using BMachine.UI.Controls;
using BMachine.UI.Services;
using CommunityToolkit.Mvvm.Input;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class SakugaPolishTests
{
    [AvaloniaTheory]
    [InlineData(650)] [InlineData(1200)]
    public void HeaderDotLabelAndDetachShareCenterlineAndInset(int viewport)
    {
        var widget = new StatWidget { Label = "EDITING", Value = "24", Suffix = "CARD",
            DisplayMode = StatDisplayMode.Bar, Width = 240, Height = 180,
            WindowCommand = new RelayCommand(() => { }) };
        var window = new Window { Width = viewport, Height = 400, Content = widget };
        window.Show();
        try
        {
            SettingsSidebarResizeTests.Flush(window);
            var open = widget.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("statWindowBtn"));
            var dot = widget.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Ellipse>().Single();
            var label = widget.FindControl<TextBlock>("StatLabel")!;
            var p = open.TranslatePoint(default, widget)!.Value;
            var d = dot.TranslatePoint(default, widget)!.Value;
            var l = label.TranslatePoint(default, widget)!.Value;
            Assert.Equal(28, open.Bounds.Width);
            Assert.Equal(28, open.Bounds.Height);
            Assert.InRange(p.Y, 16, 20);
            Assert.InRange(widget.Bounds.Width - p.X - open.Bounds.Width, 16, 20);
            Assert.InRange(d.Y + dot.Bounds.Height / 2 - p.Y - open.Bounds.Height / 2, -1, 1);
            Assert.InRange(l.Y + label.Bounds.Height / 2 - p.Y - open.Bounds.Height / 2, -1, 1);
            Assert.InRange(label.FontSize, 11, 16);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(650, false, "24")]
    [InlineData(1200, false, "123456789012")]
    [InlineData(650, true, "123456789012")]
    [InlineData(1200, true, "24")]
    public void ValueAndUnitKeepRealGapBaselineAndReadableBounds(int viewport, bool light, string value)
    {
        var widget = new StatWidget { Label = "EDITING", Value = value, Suffix = "CARD",
            DisplayMode = StatDisplayMode.Bar, Width = viewport == 650 ? 240 : 360, Height = 180,
            WindowCommand = new RelayCommand(() => { }) };
        var window = new Window { Width = viewport, Height = 400, Content = widget,
            RequestedThemeVariant = light ? ThemeVariant.Light : ThemeVariant.Dark };
        foreach (var token in ApplicationAppearance.SakugaTokens(light)) window.Resources[token.Key] = token.Value;
        window.Show();
        try
        {
            SettingsSidebarResizeTests.Flush(window);
            Verify();
            widget.Width = 240; widget.Height = 120; widget.Value = "123456789012";
            SettingsSidebarResizeTests.Flush(window); Verify();
            widget.Width = 360; widget.Height = 180; widget.Value = "24";
            SettingsSidebarResizeTests.Flush(window); Verify();
            window.Resources["TextSecondaryBrush"] = Brushes.DarkOrange;
            SettingsSidebarResizeTests.Flush(window); Verify();
            widget.Suffix = "";
            SettingsSidebarResizeTests.Flush(window);
            Assert.False(widget.FindControl<TextBlock>("PART_BarSuffix")!.IsVisible);
            var host = widget.FindControl<StatValuePanel>("PART_BarHost")!;
            Assert.InRange(host.DesiredSize.Width - widget.FindControl<TextBlock>("PART_BarValue")!.DesiredSize.Width, -1, 1);

            void Verify()
            {
                var number = widget.FindControl<TextBlock>("PART_BarValue")!;
                var unit = widget.FindControl<TextBlock>("PART_BarSuffix")!;
                var label = widget.FindControl<TextBlock>("StatLabel")!;
                var n = number.TranslatePoint(default, widget)!.Value;
                var u = unit.TranslatePoint(default, widget)!.Value;
                Assert.InRange(u.X - n.X - number.Bounds.Width, 4, 8);
                var baselineDelta = n.Y + number.TextLayout.TextLines[0].Baseline - u.Y - unit.TextLayout.TextLines[0].Baseline;
                Assert.InRange(baselineDelta, -1, 1);
                Assert.InRange(number.FontSize, 16, 72);
                Assert.InRange(unit.FontSize, 11, 18);
                Assert.InRange(label.FontSize, 11, 16);
                Assert.True(u.X + unit.Bounds.Width <= widget.Bounds.Width - 16);
                Assert.True(n.Y + number.Bounds.Height <= widget.Bounds.Height - 16,
                    $"number bottom {n.Y + number.Bounds.Height:0.##} exceeds padded bottom {widget.Bounds.Height - 16:0.##} (font {number.FontSize:0.##})");
                Assert.Equal(widget.Value, number.Text);
                Assert.Equal(((ISolidColorBrush)window.Resources["TextSecondaryBrush"]!).Color,
                    ((ISolidColorBrush)unit.Foreground!).Color);
                Assert.Equal(((ISolidColorBrush)window.Resources["TextPrimaryBrush"]!).Color,
                    ((ISolidColorBrush)number.Foreground!).Color);
                Assert.Equal(((ISolidColorBrush)window.Resources["TextSecondaryBrush"]!).Color,
                    ((ISolidColorBrush)label.Foreground!).Color);
                Assert.True(number.TextLayout.Width <= number.Bounds.Width + 1);
                Assert.True(unit.TextLayout.Width <= unit.Bounds.Width + 1);
            }
        }
        finally { window.Close(); }
    }
}
