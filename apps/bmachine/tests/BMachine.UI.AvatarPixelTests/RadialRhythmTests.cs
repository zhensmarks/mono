using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BMachine.UI.Controls;
using BMachine.UI.Models;
using BMachine.UI.RegressionTests;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.AvatarPixelTests;

public class RadialRhythmTests
{
    private static Rect Paint(Control layer)
    {
        var group = new DrawingGroup();
        using (var dc = group.Open()) layer.Render(dc);
        return group.GetBounds();
    }

    private static void Shot(Window w, string name)
    {
        if (Environment.GetEnvironmentVariable("BMACHINE_RADIAL_EVIDENCE") is not { } dir) return;
        Directory.CreateDirectory(dir);
        using var bmp = new RenderTargetBitmap(new PixelSize(320, 320));
        bmp.Render(w); bmp.Save(Path.Combine(dir, name + ".png"));
    }

    private static void Pump(int ms)
    {
        using var token = new CancellationTokenSource(ms);
        Dispatcher.UIThread.MainLoop(token.Token);
    }

    private static Point At(double radius, double degrees) => new(160 + radius * Math.Sin(degrees * Math.PI/180), 160 - radius * Math.Cos(degrees * Math.PI/180));

    [AvaloniaTheory]
    [InlineData("Sakuga", "Full", false, true)]
    [InlineData("Sakuga", "Lite", false, true)]
    [InlineData("Sakuga", "Off", false, false)]
    [InlineData("Sakuga", "Full", true, false)]
    [InlineData("Default", "Full", false, false)]
    [InlineData("Ink", "Full", false, false)]
    public async Task RealWindowOnlyPaintsAllowedLifecycleBeats(string style, string motion, bool reduced, bool expect)
    {
        var old = Environment.GetEnvironmentVariable("BMACHINE_APPDATA_ROOT");
        var root = Path.Combine(AppContext.BaseDirectory, "radial-test-" + Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable("BMACHINE_APPDATA_ROOT", root);
        var theme = await TestLicensedSakuga.CreateThemeAsync();
        var res = Application.Current!.Resources;
        var oldMotion = res["SakugaMotion"]; var oldReduced = res["SakugaReducedMotion"];
        await theme.SetApplicationStyleAsync(style, false);
        res["SakugaMotion"] = motion; res["SakugaReducedMotion"] = reduced;
        var vm = new RadialMenuViewModel(null);
        vm.ActionItems.Clear();
        var launcher = new RadialMenuItem { FullName="BUCIN", ShortName="BU", ScriptPath="psdbucin_v3.pyw", HasSubmenu=true };
        vm.ActionItems.Add(launcher); vm.ResetPage();
        var w = new RadialMenuWindow { DataContext = vm };
        var fx = w.FindControl<Control>("RhythmLayer")!;
        ToolboxWindow? toolbox = null;
        using var observation = Window.WindowOpenedEvent.AddClassHandler<ToolboxWindow>((box, _) => toolbox = box);
        bool record = expect && motion == "Full";
        try {
            Assert.NotNull(fx); Assert.False(fx.IsHitTestVisible); Assert.False(fx.Focusable);
            w.Show(); w.UpdateLayout(); Pump(250); // warm templates before capturing the reused window
            w.Hide(); Pump(80); w.Show(); w.Activate(); w.UpdateLayout();
            Assert.Equal(expect, Paint(fx).Width > 0);
            if (record) Shot(w,"01-open");
            var button = w.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("MenuButton") && b.DataContext == launcher);
            var corners = (button.TranslatePoint(default,w),button.TranslatePoint(new Point(32,32),w));
            Pump(235); Assert.Equal(0,Paint(fx).Width);
            if (record) Shot(w,"02-rest");
            w.MouseMove(At(72,launcher.Angle));
            using (var deadline = new CancellationTokenSource(2000)) {
                void Opened(object? sender, System.ComponentModel.PropertyChangedEventArgs e) {
                    if (e.PropertyName == nameof(vm.HasOuterRing) && vm.HasOuterRing) deadline.Cancel();
                }
                vm.PropertyChanged += Opened;
                try { Dispatcher.UIThread.MainLoop(deadline.Token); } finally { vm.PropertyChanged -= Opened; }
            }
            Assert.True(vm.HasOuterRing, $"visible={w.IsVisible}/{vm.IsVisible}, highlight={vm.HighlightedItem?.FullName}, angle={launcher.Angle}, surface={fx.Bounds}"); w.UpdateLayout();
            Assert.Equal(expect, Paint(fx).Width > 0);
            if (style == "Sakuga") Assert.Equal(corners,(button.TranslatePoint(default,w),button.TranslatePoint(new Point(32,32),w)));
            if (record) Shot(w,"03-fan");
            Pump(240); var fan = vm.SubmenuItems.ToArray();
            w.MouseMove(At(128,180)); w.MouseMove(At(72,launcher.Angle));
            Assert.Equal(fan,vm.SubmenuItems); Assert.Equal(0,Paint(fx).Width);
            w.KeyPressQwerty(PhysicalKey.Escape,RawInputModifiers.None);
            Assert.False(w.IsVisible); Assert.Equal(0,Paint(fx).Width);
            Pump(80); w.Show(); w.Activate(); Pump(240);
            int closes = 0; Rect whenClosing = default;
            vm.RequestClose += () => { closes++; whenClosing = Paint(fx); if (record && whenClosing.Width > 0) Shot(w,"04-pick-before-hide"); w.Hide(); };
            w.UpdateScreenPointer(w.PointToScreen(At(0,0)),true);
            Assert.Equal(1,closes); Assert.Equal(0,whenClosing.Width);
            Pump(80); w.Show(); w.Activate(); w.MouseMove(At(72,launcher.Angle)); Pump(650);
            var target = Assert.Single(vm.SubmenuItems,i => i.FullName.Contains("Ganda", StringComparison.OrdinalIgnoreCase));
            var other = vm.SubmenuItems.First(i=>i!=target);
            w.MouseMove(At(128,other.Angle));
            var picked = At(128,target.Angle);
            if (motion == "Lite") { w.MouseDown(picked,MouseButton.Left); w.MouseUp(picked,MouseButton.Left); }
            else w.UpdateScreenPointer(w.PointToScreen(picked),true);
            Assert.Equal(2,closes); Assert.False(w.IsVisible); Assert.Equal(expect,whenClosing.Width > 0);
            if(expect) Assert.True(((Vector)(whenClosing.Center-picked)).Length < 26);
            Assert.Equal(0,Paint(fx).Width); Dispatcher.UIThread.RunJobs();
            Assert.Equal(ToolboxTab.MantraGanda,Assert.IsType<ToolboxViewModel>(toolbox!.DataContext).CurrentTab);
        } finally {
            toolbox?.Close(); w.Close(); await theme.SetApplicationStyleAsync("Default",false);
            if (oldMotion == null) res.Remove("SakugaMotion"); else res["SakugaMotion"] = oldMotion;
            if (oldReduced == null) res.Remove("SakugaReducedMotion"); else res["SakugaReducedMotion"] = oldReduced;
            Environment.SetEnvironmentVariable("BMACHINE_APPDATA_ROOT",old);
            try { if (Directory.Exists(root)) Directory.Delete(root,true); } catch (IOException) { /* SQLite pool may retain the isolated DB until testhost exit. */ }
        }
    }
}
