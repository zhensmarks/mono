using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BMachine.UI.RegressionTests;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.CompactPixelTests;

public class SettingsSelectionPresenterTests
{
    static void Flush(Window w) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); Dispatcher.UIThread.RunJobs(); }
    static void Tap(Window w, PhysicalKey key) { w.KeyPressQwerty(key, RawInputModifiers.None); w.KeyReleaseQwerty(key, RawInputModifiers.None); Flush(w); }

    [AvaloniaTheory]
    [InlineData("Default", false)][InlineData("Default", true)]
    [InlineData("Ink", false)][InlineData("Ink", true)]
    [InlineData("Sakuga", false)][InlineData("Sakuga", true)]
    public async Task SidebarOwnsSelectionPaintAndKeyboardFocus(string style, bool light)
    {
        var previous = Environment.GetEnvironmentVariable("BMACHINE_APPDATA_ROOT");
        var scratch = Environment.GetEnvironmentVariable("BMACHINE_SETTINGS_TEST_ROOT") ?? throw new InvalidOperationException("Isolated scratch required");
        var root = Path.Combine(scratch, Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        Environment.SetEnvironmentVariable("BMACHINE_APPDATA_ROOT", root);
        var app = Application.Current!;
        var semi = new StyleInclude(new Uri("avares://BMachine.UI/")) { Source = new Uri("avares://Semi.Avalonia/Themes/Index.axaml") };
        app.Styles.Insert(0, semi);
        var faces = new StyleInclude(new Uri("avares://BMachine.UI/")) { Source = new Uri("avares://BMachine.UI/Styles/SakugaControls.axaml") };
        app.Styles.Add(faces);
        var theme = await TestLicensedSakuga.CreateThemeAsync();
        await theme.SetApplicationStyleAsync(style, false);
        theme.SetTheme(light ? BMachine.SDK.ThemeVariantType.Light : BMachine.SDK.ThemeVariantType.Dark);
        var vm = new SettingsViewModel { SelectedMenuIndex = 0 };
        var view = new SettingsView { DataContext = vm };
        var w = new Window { Content = view, Width = 1100, Height = 720 };
        var lines = new List<string>(); var failures = new List<string>();
        var dir = Environment.GetEnvironmentVariable("BMACHINE_SETTINGS_EVIDENCE")!; Directory.CreateDirectory(dir);
        var prefix = style + (light ? "-light" : "-dark");
        try
        {
            w.Show(); Flush(w);
            // Settings initialization may reload persisted style: explicitly restore the requested matrix entry.
            await theme.SetApplicationStyleAsync(style, false); Flush(w);
            var item = view.FindControl<ListBoxItem>("SettingsItemGeneral")!;
            var presenter = item.GetVisualDescendants().OfType<ContentPresenter>().Single(p => p.Name == "PART_ContentPresenter");
            var rail = item.GetVisualDescendants().OfType<Border>().Single(p => p.Name == "Indicator");
            var face = item.GetVisualDescendants().OfType<Border>().Single(p => p.Name == "PART_Root");
            // Settle native transitions deterministically; do not change state paint.
            rail.Transitions = null; item.Transitions = null;
            await Task.Delay(350); Flush(w);
            void Capture(string state)
            {
                Flush(w);
                using var bmp = new RenderTargetBitmap(new PixelSize(1100,720)); bmp.Render(w); bmp.Save(Path.Combine(dir,prefix+"-"+state+".png"));
                lines.Add($"{state}: selected={item.IsSelected}; hover={item.IsPointerOver}; focus={item.IsFocused}; presenter={presenter.Bounds}; border={presenter.BorderThickness}; brush={presenter.BorderBrush}; rail={rail.Bounds}; rootBorder={face.BorderThickness}; rootBrush={face.BorderBrush}");
                if (presenter.BorderThickness != new Thickness(0)) failures.Add(state+": unintended presenter border "+presenter.BorderThickness);
                if (item.IsFocused && face.BorderThickness != new Thickness(1)) failures.Add(state+": missing focus frame");
                if (!item.IsFocused && face.BorderBrush is Avalonia.Media.ISolidColorBrush brush && brush.Color.A != 0)
                    failures.Add(state+": focus frame painted without keyboard focus");
            }
            Capture("selected");
            var pt = face.TranslatePoint(new Point(80,18),w)!.Value;
            w.MouseMove(pt); Flush(w); Assert.True(item.IsPointerOver); Capture("hover");
            w.MouseMove(new Point(1000,690)); Assert.True(item.Focus(NavigationMethod.Tab)); Flush(w);
            Assert.True(item.IsFocused); Capture("keyboard-focus");
            if (face.BorderThickness != new Thickness(1)) failures.Add("selected keyboard focus must have visible 1-DIP frame");
            Tap(w,PhysicalKey.ArrowDown); Assert.Equal(1, vm.SelectedMenuIndex);
            var next = view.FindControl<ListBoxItem>("SettingsItemAppearance")!; Assert.True(next.IsFocused); Assert.True(next.IsSelected);
            Tap(w,PhysicalKey.ArrowUp); Assert.Equal(0, vm.SelectedMenuIndex); Assert.True(item.IsFocused); Capture("keyboard-return");
            Assert.Equal(3,rail.Width); Assert.Equal(14,rail.Height);
            Assert.True(rail.IsEffectivelyVisible);
            File.WriteAllLines(Path.Combine(dir,prefix+".txt"),lines);
            Assert.True(failures.Count == 0,string.Join("; ",failures));
        }
        finally
        {
            w.Close(); await theme.SetApplicationStyleAsync("Default",false);
            app.Styles.Remove(faces); app.Styles.Remove(semi);
            Environment.SetEnvironmentVariable("BMACHINE_APPDATA_ROOT", previous);
        }
    }
}
