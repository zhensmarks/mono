using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using BMachine.UI.Controls;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class SakugaWebInteractionTests
{
    private static void Configure(bool enabled = true, string motion = "Full", bool reduced = false)
    {
        Application.Current!.Resources["SakugaEnabled"] = enabled;
        Application.Current.Resources["SakugaMotion"] = motion;
        Application.Current.Resources["SakugaReducedMotion"] = reduced;
    }

    private static SakugaFxHost? Host(Control control) =>
        AdornerLayer.GetAdornerLayer(control)?.Children.OfType<SakugaFxHost>().SingleOrDefault();

    private static void ClearHost(Control control)
    {
        if (Host(control) is { } host) AdornerLayer.GetAdornerLayer(control)!.Children.Remove(host);
    }

    [AvaloniaTheory]
    [InlineData("radio", "pon")]
    [InlineData("slider", "shu")]
    [InlineData("numeric", null)] // Programmatic updates are not native step transactions.
    [InlineData("expand", "basa")]
    [InlineData("collapse", "pachin")]
    [InlineData("tabs", "shu")]
    [InlineData("progress", "gogo")]
    [InlineData("complete", "don")]
    [InlineData("uncheck", "fuwa")]
    public void NativeStateChangesMapOriginalVocabulary(string kind, string expected)
    {
        Configure();
        Control control = kind switch
        {
            "radio" => new RadioButton { IsChecked = false },
            "slider" => new Slider { Minimum = 0, Maximum = 100, Value = 0 },
            "numeric" => new NumericUpDown { Value = 0 },
            "expand" => new Expander { IsExpanded = false, Header = "Expand" },
            "collapse" => new Expander { IsExpanded = true, Header = "Collapse" },
            "tabs" => new TabControl { Items = { new TabItem { Header = "A" }, new TabItem { Header = "B" } }, SelectedIndex = 0 },
            "uncheck" => new CheckBox { IsChecked = true },
            _ => new ProgressBar { Minimum = 10, Maximum = 110, Value = 10 }
        };
        var window = new Window { Width = 400, Height = 240, Content = control };
        try
        {
            window.Show(); SettingsSidebarResizeTests.Flush(window);
            // Also exercises opting in after the control is already attached.
            SakugaWebInteraction.SetEnabled(control, true);
            switch (control)
            {
                case RadioButton radio: radio.IsChecked = true; Assert.True(radio.IsChecked); break;
                case CheckBox check: check.IsChecked = false; Assert.False(check.IsChecked); break;
                case Slider slider: slider.Value = 60; Assert.Equal(60, slider.Value); break;
                case NumericUpDown numeric: numeric.Value = 1; Assert.Equal(1m, numeric.Value); break;
                case Expander expander: expander.IsExpanded = !expander.IsExpanded; break;
                case TabControl tabs: tabs.SelectedIndex = 1; Assert.Equal(1, tabs.SelectedIndex); break;
                case ProgressBar progress: progress.Value = kind == "complete" ? 110 : 60; break;
            }
            Assert.Equal(expected, Host(control)?.LastWord);
            if (expected is null) Assert.Null(Host(control));
            else Assert.False(Host(control)!.IsHitTestVisible);
            SettingsSidebarResizeTests.Flush(window);
        }
        finally { window.Close(); Configure(false); }
    }

    [AvaloniaTheory]
    [InlineData(false, "Full", false)]
    [InlineData(true, "Off", false)]
    [InlineData(true, "Lite", false)]
    [InlineData(true, "Full", true)]
    public void MotionAndThemeGatesDoNotCreateIdleHost(bool enabled, string motion, bool reduced)
    {
        Configure(enabled, motion, reduced);
        var control = new CheckBox();
        SakugaWebInteraction.SetEnabled(control, true);
        var window = new Window { Width = 400, Height = 240, Content = control };
        try
        {
            window.Show(); SettingsSidebarResizeTests.Flush(window);
            control.IsChecked = true;
            Assert.True(control.IsChecked);
            Assert.Null(Host(control));
        }
        finally { window.Close(); Configure(false); }
    }

    [AvaloniaFact]
    public void DisableDetachAndReattachReliablyRestoreOneSubscription()
    {
        Configure();
        var control = new CheckBox();
        var window = new Window { Width = 400, Height = 240, Content = control };
        try
        {
            window.Show(); SettingsSidebarResizeTests.Flush(window);
            SakugaWebInteraction.SetEnabled(control, false); // Production styles now opt in; exercise explicit disable.
            control.IsChecked = true; // explicit opt-in is required after disabling
            Assert.Null(Host(control));
            SakugaWebInteraction.SetEnabled(control, true);
            SakugaWebInteraction.SetEnabled(control, false);
            control.IsChecked = false;
            Assert.Null(Host(control));
            SakugaWebInteraction.SetEnabled(control, true);
            control.IsChecked = true;
            Assert.Equal("zuza", Host(control)?.LastWord);
            ClearHost(control);
            window.Content = null;
            control.IsChecked = false; // detached changes must not create a host
            window.Content = control;
            SettingsSidebarResizeTests.Flush(window);
            Assert.Null(Host(control));
            control.IsChecked = true;
            Assert.Equal("zuza", Host(control)?.LastWord);
            SakugaWebInteraction.SetEnabled(control, false);
            ClearHost(control);
            control.IsChecked = false;
            Assert.Null(Host(control));
        }
        finally { window.Close(); Configure(false); }
    }

    [AvaloniaFact]
    public void TextEditingUsesDustWithoutSwallowingInputOrReadingText()
    {
        Configure();
        var control = new TextBox();
        SakugaWebInteraction.SetEnabled(control, true);
        var window = new Window { Width = 400, Height = 240, Content = control };
        try
        {
            window.Show(); SettingsSidebarResizeTests.Flush(window);
            control.Focus();
            window.KeyTextInput("native");
            Assert.Equal("native", control.Text);
            Assert.Equal("fuwa", Host(control)?.LastWord);
            ClearHost(control);
            control.IsReadOnly = true;
            window.KeyTextInput("ignored");
            Assert.Equal("native", control.Text);
            Assert.Null(Host(control));
        }
        finally { window.Close(); Configure(false); }
    }

    [AvaloniaFact]
    public void ProgressOnlyCompletesAtRealMaximumAndIndeterminateNeverCompletes()
    {
        Configure(motion: "Lite");
        var control = new ProgressBar { Maximum = 100, Value = 0 };
        SakugaWebInteraction.SetEnabled(control, true);
        var window = new Window { Width = 400, Height = 240, Content = control };
        try
        {
            window.Show(); SettingsSidebarResizeTests.Flush(window);
            control.Value = 99;
            Assert.Null(Host(control));
            control.Value = 100;
            Assert.Equal("don", Host(control)?.LastWord);
            ClearHost(control);
            control.Value = 100;
            Assert.Null(Host(control));
            control.Value = 0;
            control.IsIndeterminate = true;
            control.Value = 100;
            Assert.Null(Host(control));
        }
        finally { window.Close(); Configure(false); }
    }

    [AvaloniaFact]
    public void RadioDeselectionAndHiddenDisabledControlsAreSilent()
    {
        Configure();
        var control = new RadioButton { IsChecked = true };
        SakugaWebInteraction.SetEnabled(control, true);
        var window = new Window { Width = 400, Height = 240, Content = control };
        try
        {
            window.Show(); SettingsSidebarResizeTests.Flush(window);
            control.IsChecked = false;
            Assert.Null(Host(control));
            control.IsVisible = false;
            control.IsChecked = true;
            Assert.Null(Host(control));
            control.IsVisible = true;
            control.IsChecked = false;
            control.IsEnabled = false;
            control.IsChecked = true;
            Assert.Null(Host(control));
        }
        finally { window.Close(); Configure(false); }
    }

    [AvaloniaFact]
    public void CheckBoxAcceptedChangeUsesSlashVocabularyWithoutChangingValue()
    {
        Configure();
        var control = new CheckBox { Content = "Check" };
        SakugaWebInteraction.SetEnabled(control, true);
        var window = new Window { Width = 400, Height = 240, Content = control };
        try
        {
            window.Show(); SettingsSidebarResizeTests.Flush(window);
            control.IsChecked = true;
            Assert.True(control.IsChecked);
            Assert.Equal("zuza", AdornerLayer.GetAdornerLayer(control)?.Children.OfType<SakugaFxHost>().SingleOrDefault()?.LastWord);
        }
        finally { window.Close(); Configure(false); }
    }
}
