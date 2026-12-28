using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Avalonia.Media;
using BMachine.UI.Controls;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class SakugaPaintedToggleTests
{
    [AvaloniaFact]
    public void PressPortExistsWithoutReplacingNativeButtonTransform()
    {
        var type = typeof(SakugaToggleVisual).Assembly.GetType("BMachine.UI.Controls.SakugaPressVisual");
        Assert.NotNull(type);
        var button = new Button { Content = "Confirm", RenderTransform = new RotateTransform(7) };
        var original = button.RenderTransform;
        type.GetMethod("SetEnabled")!.Invoke(null, new object[] { button, true });
        Assert.Same(original, button.RenderTransform);
        type.GetMethod("SetEnabled")!.Invoke(null, new object[] { button, false });
        Assert.Same(original, button.RenderTransform);
    }

    [AvaloniaFact]
    public void SharedPaintedAssetsAreBoundedAndReused()
    {
        var (first, source) = SakugaToggleVisual.PaintedFrames.Get(12, 62);
        Assert.InRange(first.PixelSize.Width, 496, 1024);
        Assert.True(source.Width > 0);
        for (int i = 0; i < 100; i++)
            Assert.Same(first, SakugaToggleVisual.PaintedFrames.Get(1 + i % 41, 62).image);
        var (largest, _) = SakugaToggleVisual.PaintedFrames.Get(12, 128);
        Assert.Equal(1024, largest.PixelSize.Width);
        SakugaToggleVisual.PaintedFrames.Get(0, 128);
        SakugaToggleVisual.PaintedFrames.Get(42, 128);
        // Headless's mock decoder returns square images; real encoded dimensions are asserted below.
        Assert.InRange(SakugaToggleVisual.PaintedFrames.DecodedBytes, 1, 4325376);
        using var png = Avalonia.Platform.AssetLoader.Open(new Uri("avares://BMachine.UI/Assets/Sakuga/web-toggle/atlas.png"));
        var header = new byte[24]; png.ReadExactly(header);
        Assert.Equal(1024, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(16, 4)));
        Assert.Equal(834, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(20, 4)));
    }

    [AvaloniaFact]
    public void PressSquashesNativeFaceAndRestoresTransformsAndCommand()
    {
        Application.Current!.Resources["SakugaEnabled"] = true;
        Application.Current.Resources["SakugaMotion"] = "Full";
        Application.Current.Resources["SakugaReducedMotion"] = false;
        var button = new Button { Content = "Confirm", Width = 160, Height = 60, RenderTransform = new RotateTransform(7) };
        button.Classes.Add("primary");
        var original = button.RenderTransform;
        int clicks = 0; button.Click += (_, _) => clicks++;
        var window = new Window { Content = button, Width = 300, Height = 200 };
        window.Show();
        try
        {
            SettingsSidebarResizeTests.Flush(window);
            var face = button.GetVisualDescendants().OfType<Control>().First(c => c.Name == "PART_ContentPresenter");
            var faceOriginal = new RotateTransform(3); face.RenderTransform = faceOriginal;
            SakugaPressVisual.SetEnabled(button, true);
            var point = button.TranslatePoint(new Point(80, 30), window)!.Value;
            window.MouseDown(point, MouseButton.Left);
            Assert.True(button.IsPressed);
            var group = Assert.IsType<TransformGroup>(face.RenderTransform);
            Assert.Contains(faceOriginal, group.Children);
            Assert.Same(original, button.RenderTransform);
            var states = (System.Runtime.CompilerServices.ConditionalWeakTable<Button, SakugaPressVisual.PressState>)typeof(SakugaPressVisual)
                .GetField("States", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!.GetValue(null)!;
            Assert.True(states.TryGetValue(button, out var state));
            for (int i = 0; i < 30; i++) state.Step(1d / 30);
            var scale = group.Children.OfType<ScaleTransform>().Single();
            Assert.InRange(scale.ScaleY, .49, .51);
            Assert.InRange(scale.ScaleX, 1.11, 1.13);
            Application.Current.Resources["SakugaReducedMotion"] = true;
            Assert.Same(faceOriginal, face.RenderTransform);
            Application.Current.Resources["SakugaReducedMotion"] = false;
            window.MouseUp(point, MouseButton.Left);
            Assert.Equal(1, clicks);
            var releaseGroup = Assert.IsType<TransformGroup>(face.RenderTransform);
            state.Step(.21);
            Assert.True(releaseGroup.Children.OfType<ScaleTransform>().Single().ScaleY > 1);
            for (int i = 0; i < 100; i++) state.Step(1d / 30);
            Assert.Same(faceOriginal, face.RenderTransform);
            window.MouseDown(point, MouseButton.Left);
            SakugaPressVisual.SetEnabled(button, false);
            Assert.Same(faceOriginal, face.RenderTransform);
            Assert.Same(original, button.RenderTransform);
            SakugaPressVisual.SetEnabled(button, true);
            window.MouseDown(point, MouseButton.Left);
            window.Content = null;
            Assert.Same(faceOriginal, face.RenderTransform);
            Assert.Same(original, button.RenderTransform);
        }
        finally { window.Close(); Application.Current.Resources["SakugaEnabled"] = false; }
    }

    [AvaloniaTheory]
    [InlineData("Off", false)]
    [InlineData("Full", true)]
    public void PressOffAndReducedMotionKeepStaticNativeFace(string motion, bool reduced)
    {
        Application.Current!.Resources["SakugaEnabled"] = true;
        Application.Current.Resources["SakugaMotion"] = motion;
        Application.Current.Resources["SakugaReducedMotion"] = reduced;
        var button = new Button { Content = "Static", Width = 160, Height = 60 };
        var window = new Window { Content = button, Width = 300, Height = 200 };
        window.Show();
        try
        {
            SettingsSidebarResizeTests.Flush(window);
            var face = button.GetVisualDescendants().OfType<Control>().First(c => c.Name == "PART_ContentPresenter");
            var original = face.RenderTransform;
            SakugaPressVisual.SetEnabled(button, true);
            var point = button.TranslatePoint(new Point(80, 30), window)!.Value;
            window.MouseDown(point, MouseButton.Left);
            Assert.True(button.IsPressed);
            Assert.Same(original, face.RenderTransform);
            window.MouseUp(point, MouseButton.Left);
            Assert.Same(original, face.RenderTransform);
        }
        finally { window.Close(); Application.Current.Resources["SakugaEnabled"] = false; }
    }

    [AvaloniaFact]
    public void PaintedToggleDetachesAndReattachesWithoutRetainingAdorner()
    {
        Application.Current!.Resources["SakugaEnabled"] = true;
        Application.Current.Resources["SakugaMotion"] = "Off";
        var toggle = new ToggleSwitch { Content = "Native state" };
        SakugaToggleVisual.SetEnabled(toggle, true);
        var window = new Window { Content = toggle, Width = 300, Height = 200 };
        window.Show();
        try
        {
            SettingsSidebarResizeTests.Flush(window);
            var layer = Avalonia.Controls.Primitives.AdornerLayer.GetAdornerLayer(toggle)!;
            Assert.Single(layer.Children.OfType<SakugaToggleVisual>());
            toggle.IsChecked = true;
            Assert.Equal(42, layer.Children.OfType<SakugaToggleVisual>().Single().Frame);
            window.Content = null;
            Assert.Empty(layer.Children.OfType<SakugaToggleVisual>());
            window.Content = toggle;
            SettingsSidebarResizeTests.Flush(window);
            var visual = Assert.Single(layer.Children.OfType<SakugaToggleVisual>());
            toggle.IsChecked = false;
            Assert.Equal(0, visual.Frame);
            SakugaToggleVisual.SetEnabled(toggle, false);
            Assert.Empty(layer.Children.OfType<SakugaToggleVisual>());
        }
        finally { window.Close(); Application.Current.Resources["SakugaEnabled"] = false; }
    }

    [AvaloniaFact]
    public void PaintedToggleUsesOriginalThirtyFpsSequences()
    {
        var method = typeof(SakugaToggleVisual).GetMethod("SequenceFrame", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        Assert.NotNull(method);
        int Frame(bool on, double seconds) => (int)method.Invoke(null, new object[] { on, seconds })!;
        Assert.Equal(0, Frame(true, 0));
        Assert.Equal(15, Frame(true, .5));
        Assert.Equal(42, Frame(true, 1.4));
        Assert.Equal(42, Frame(true, 20));
        Assert.Equal(11, Frame(false, 0));
        Assert.Equal(6, Frame(false, 5d / 30));
        Assert.Equal(0, Frame(false, 11d / 30));
    }
}
