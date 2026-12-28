using Avalonia;
using Avalonia.Controls;
using Avalonia.Automation;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media.Imaging;
using BMachine.UI.Views;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BMachine.UI.Services;
using BMachine.UI.Views.Controls;
using BMachine.UI.RegressionTests;
using Xunit;

namespace BMachine.UI.AvatarPixelTests;
public class SakugaNotifyStackTests
{
    [AvaloniaFact]
    public async Task ProductionServiceStacksNewestFirst()
    {
        var theme = await TestLicensedSakuga.CreateThemeAsync();
        await theme.SetApplicationStyleAsync("Sakuga", false);
        var toast = new InAppToast();
        var window = new Window { Width = 240, Height = 200, Content = toast };
        try
        {
            window.Show();
            var service = ToastNotificationService.Instance;
            service.RegisterToastControl(toast);
            service.ShowInfo("Saved"); service.ShowError("Offline");
            Dispatcher.UIThread.RunJobs(); window.UpdateLayout();
            Assert.Equal(new[] { "Offline", "Saved" }, toast.GetVisualDescendants().OfType<TextBlock>().Where(x => x.IsEffectivelyVisible && x.Text is "Saved" or "Offline").Select(x=>x.Text));
        }
        finally { window.Close(); await theme.SetApplicationStyleAsync("Default", false); }
    }
    [AvaloniaFact]
    public async Task UnlicensedSelectionUsesOrdinaryToast()
    {
        var theme=new ThemeService(new FakeDatabase()); await theme.SetApplicationStyleAsync("Sakuga",false);
        var toast=new InAppToast();var w=new Window {Width=400,Height=180,Content=toast};
        try
        {
            w.Show();var s=ToastNotificationService.Instance;s.RegisterToastControl(toast);s.ShowError("No license");Flush(w);
            Assert.Empty(Rows(toast));Assert.True(toast.FindControl<Border>("ToastBorder")!.IsEffectivelyVisible);
            Assert.Equal("No license",toast.Message);
        }
        finally {w.Close();await theme.SetApplicationStyleAsync("Default",false);}
    }

    private static void Flush(Window w) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); Dispatcher.UIThread.RunJobs(); }
    private static Button[] Rows(Control root) => root.GetVisualDescendants().OfType<Button>().Where(b=>b.Classes.Contains("notifyCard")).ToArray();
    private static void Press(Window w, Button button)
    {
        Assert.True(button.Focus()); w.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None); w.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None); Flush(w);
    }

    [AvaloniaFact]
    public async Task DashboardReceivesBoundedBurstAndKeyboardCanDismissOrClear()
    {
        var theme=await TestLicensedSakuga.CreateThemeAsync(); await theme.SetApplicationStyleAsync("Sakuga",false);
        var dashboard=new DashboardView();
        var w=new Window { Width=320,Height=260,Content=dashboard };
        try
        {
            w.Show(); Flush(w);
            Application.Current!.Resources["SakugaReducedMotion"]=true;
            var s=ToastNotificationService.Instance;
            await Task.Run(()=>{for(int i=0;i<45;i++) s.ShowInfo($"Arrival {i}");});
            s.ShowSuccess("Saved changes");s.ShowWarning("Check destination folder");s.ShowWarning("Check destination folder"); s.ShowError("Export failed"); Flush(w);
            var rows=Rows(dashboard); Assert.Equal(3,rows.Length);
            Assert.Equal(new[]{"Dismiss Error: Export failed","Dismiss Warning: Check destination folder, 2 occurrences","Dismiss Success: Saved changes"},rows.Select(AutomationProperties.GetName));
            foreach(var row in rows) { var pt=row.TranslatePoint(default,w)!.Value; Assert.InRange(pt.X,0,w.Width-row.Bounds.Width); Assert.InRange(pt.Y,0,w.Height-row.Bounds.Height); }
            Assert.All(rows,row=>Assert.Equal(0,((Avalonia.Media.TranslateTransform)row.RenderTransform!).X));
            var stack=dashboard.GetVisualDescendants().OfType<NotifyStack>().Single();
            var toast=dashboard.FindControl<InAppToast>("AppToast")!;
            using (var bmp=new RenderTargetBitmap(new PixelSize((int)toast.Bounds.Width,(int)toast.Bounds.Height)))
            {
                bmp.Render(toast);using var bytes=new MemoryStream();bmp.Save(bytes);
                using var pixels=SkiaSharp.SKBitmap.Decode(bytes.ToArray());
                foreach(var row in rows)
                {
                    var pt=row.TranslatePoint(default,toast)!.Value;
                    var border=pixels.GetPixel((int)(pt.X+row.Bounds.Width/2),(int)pt.Y);
                    var paper=pixels.GetPixel((int)(pt.X+row.Bounds.Width/2),(int)pt.Y+4);
                    Assert.Equal((byte)255,border.Alpha); Assert.Equal((byte)255,paper.Alpha);Assert.NotEqual(border,paper);
                }
                if(Environment.GetEnvironmentVariable("BMACHINE_SURFACE_SHOTS") is {Length:>0} dir)
                {Directory.CreateDirectory(dir);File.WriteAllBytes(Path.Combine(dir,"notify-stack.png"),bytes.ToArray());}
            }
            Press(w,rows[1]); Assert.Equal(2,Rows(stack).Length);
            Press(w,stack.FindControl<Button>("ClearButton")!); Assert.Empty(Rows(stack)); Assert.False(stack.IsVisible);
            w.Content=null; s.ShowInfo("Detached"); w.Content=dashboard; Flush(w); Assert.Empty(Rows(dashboard));
            s.ShowInfo("Reattached"); Flush(w); Assert.Single(Rows(dashboard));
        }
        finally {w.Close(); await theme.SetApplicationStyleAsync("Default",false);}
    }

    [AvaloniaTheory]
    [InlineData("Default")][InlineData("Ink")]
    public async Task StyleSwitchRestoresSerialToastWithoutReplayingOldCards(string style)
    {
        var theme=await TestLicensedSakuga.CreateThemeAsync(); await theme.SetApplicationStyleAsync("Sakuga",false);
        var toast=new InAppToast();var w=new Window {Width=400,Height=200,Content=toast};
        try
        {
            w.Show();var s=ToastNotificationService.Instance;s.RegisterToastControl(toast);
            s.ShowInfo("Prior");Flush(w);Assert.Single(Rows(toast));
            await theme.SetApplicationStyleAsync(style,false);Flush(w);Assert.Empty(Rows(toast));
            s.ShowError("First");s.ShowWarning("Second"); Flush(w);
            Assert.True(toast.IsVisible);Assert.Equal("First",toast.Message);Assert.True(toast.FindControl<Border>("ToastBorder")!.IsEffectivelyVisible);
            await Task.Delay(3650); Flush(w);Assert.Equal("Second",toast.Message);Assert.Empty(Rows(toast));
        }
        finally {w.Close();await theme.SetApplicationStyleAsync("Default",false);}
    }
    [AvaloniaFact]
    public async Task DuplicateRefreshesOnlyItsOwnExpiry()
    {
        var theme=await TestLicensedSakuga.CreateThemeAsync(); await theme.SetApplicationStyleAsync("Sakuga",false);
        var toast=new InAppToast();var w=new Window {Width=260,Height=200,Content=toast};
        try
        {
            w.Show(); var s=ToastNotificationService.Instance; s.RegisterToastControl(toast);
            s.ShowError("A");s.ShowError("B");Flush(w); await Task.Delay(1400);
            s.ShowError("A");Flush(w);await Task.Delay(1750);Flush(w);
            Assert.Equal("Dismiss Error: A, 2 occurrences",AutomationProperties.GetName(Assert.Single(Rows(toast))));
            await Task.Delay(1450);Flush(w);Assert.Empty(Rows(toast));
        }
        finally {w.Close(); await theme.SetApplicationStyleAsync("Default",false);}
    }
    // Avalonia.Headless does not drive DispatcherTimer on wall-clock delays. Exercise
    // the actual callback registered on the shared production scheduler, not a mirror.
    private static IEnumerable<Action> ActiveFrames() => (IEnumerable<Action>)typeof(InAppToast).Assembly
        .GetType("BMachine.UI.Controls.SakugaScheduler",true)!.GetField("Active",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static)!.GetValue(null)!;
    private static void PumpStackFrame(NotifyStack stack) => Assert.Single(ActiveFrames(),a=>a.Target==stack)();

    [AvaloniaFact]
    public async Task FullMotionLandsInSlotAndStopsOnReduction()
    {
        var theme=await TestLicensedSakuga.CreateThemeAsync();await theme.SetApplicationStyleAsync("Sakuga",false);
        Application.Current!.Resources["SakugaMotion"]="Full"; Application.Current.Resources["SakugaReducedMotion"]=false;
        var toast=new InAppToast(); var w=new Window { Width=290,Height=180,Content=toast };
        try
        {
            w.Show(); var s=ToastNotificationService.Instance;s.RegisterToastControl(toast);s.ShowInfo("Incoming");Flush(w);
            var card=Assert.Single(Rows(toast)); var offset=(Avalonia.Media.TranslateTransform)card.RenderTransform!;
            if (!SakugaMotionPolicy.IsReduced(false))
            {
                Assert.True(offset.X<0);
                var stack=toast.GetVisualDescendants().OfType<NotifyStack>().Single();
                await Task.Delay(420); PumpStackFrame(stack); Flush(w);
                Assert.Equal(0,offset.X);Assert.Equal(0,offset.Y);Assert.DoesNotContain(ActiveFrames(),a=>a.Target==stack);
                s.ShowError("Second"); Flush(w);Assert.True(((Avalonia.Media.TranslateTransform)Rows(toast)[0].RenderTransform!).X<0);
                Application.Current.Resources["SakugaReducedMotion"]=true;PumpStackFrame(stack);Flush(w);Assert.All(Rows(toast),row=>Assert.Equal(0,((Avalonia.Media.TranslateTransform)row.RenderTransform!).X));
            }
            else Assert.Equal(0,offset.X);
        }
        finally {w.Close();await theme.SetApplicationStyleAsync("Default",false);}
    }
}