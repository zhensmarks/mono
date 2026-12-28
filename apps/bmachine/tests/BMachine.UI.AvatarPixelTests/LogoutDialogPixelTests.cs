using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BMachine.App.ViewModels;
using BMachine.App.Views;
using BMachine.UI.Controls;
using BMachine.UI.RegressionTests;
using Xunit;

namespace BMachine.UI.AvatarPixelTests;

public class LogoutDialogPixelTests
{
    [AvaloniaTheory]
    [InlineData(false, 240)]
    [InlineData(true, 340)]
    public async Task ProductionLogoutRendersOpaqueBodyAndSemanticFaces(bool light, double height)
    {
        var theme = await TestLicensedSakuga.CreateThemeAsync();
        theme.SetTheme(light ? BMachine.SDK.ThemeVariantType.Light : BMachine.SDK.ThemeVariantType.Dark);
        await theme.SetApplicationStyleAsync("Sakuga", false);
        var app = Application.Current!;
        app.Resources["SakugaReducedMotion"] = true;
        var styles = new StyleInclude(new Uri("avares://BMachine.UI/")) {Source = new Uri("avares://BMachine.UI/Styles/SakugaControls.axaml")};
        app.Styles.Add(styles);
        var vm = (MainWindowViewModel)RuntimeHelpers.GetUninitializedObject(typeof(MainWindowViewModel));
        vm.IsExitConfirmOpen = true;
        var window = new MainWindow {Width = 520, Height = height, DataContext = vm};
        // Use installed fonts only; no substitute view/template is constructed.
        foreach(var text in window.GetLogicalDescendants().OfType<TextBlock>()) text.FontFamily = FontFamily.Default;
        try
        {
            window.Show(); Flush(window);
            var surface = window.FindControl<Border>("LogoutDialogSurface")!;
            Assert.Equal("Overlay", SakugaSurfaceArt.GetKind(surface));
            Assert.IsType<DrawingBrush>(surface.Background);
            var buttons = surface.GetVisualDescendants().OfType<Button>().ToArray();
            Assert.Equal(3, buttons.Length);
            Assert.Same(vm.ConfirmExitCommand, buttons.Single(b => ReferenceEquals(b.Command, vm.ConfirmExitCommand)).Command);
            Assert.Same(vm.CancelExitCommand, buttons.Single(b => ((TextBlock)b.Content!).Text == "Cancel").Command);
            Assert.Same(vm.RestartApplicationCommand, buttons.Single(b => ((TextBlock)b.Content!).Text == "Restart").Command);
            foreach (var b in buttons)
            {
                Assert.True(b.IsEffectivelyEnabled);
                var face = b.GetVisualDescendants().OfType<ContentPresenter>().Single(p => p.Name == "PART_ContentPresenter");
                Assert.Equal(b.FindResource("SakugaPaperBrush"), face.Background);
                Assert.True(face.BoxShadow.Count > 0);
            }
            using var body = Render(surface);
            // Pixel away from the centered text/icon and outside the rounded edge.
            // Transparent/striped-only art previously let underlying dashboard content show here.
            var pixel = ReadPixel(body, 12, (int)body.PixelSize.Height / 2);
            Assert.Equal(255, pixel[3]);
            if (Environment.GetEnvironmentVariable("BMACHINE_LOGOUT_SHOTS") is {Length: > 0} dir)
            {
                Directory.CreateDirectory(dir);
                var mode = light ? "light" : "dark";
                body.Save(Path.Combine(dir, $"logout-body-{mode}.png"));
                using var shot = Render(window);
                shot.Save(Path.Combine(dir, $"logout-production-{mode}-{(int)height}.png"));
            }
            // Exercise the production cancel binding, never execute signout/restart.
            vm.CancelExitCommand.Execute(null); Flush(window);
            Assert.False(window.FindControl<Grid>("LogoutDialogOverlay")!.IsVisible);
        }
        finally
        {
            window.Close(); app.Styles.Remove(styles);
            await theme.SetApplicationStyleAsync("Default", false);
            app.Resources["SakugaReducedMotion"] = false;
        }
    }
    private static void Flush(Window w) {Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); Dispatcher.UIThread.RunJobs();}
    private static RenderTargetBitmap Render(Control c)
    {
        var bmp = new RenderTargetBitmap(new PixelSize((int)Math.Ceiling(c.Bounds.Width), (int)Math.Ceiling(c.Bounds.Height)));
        bmp.Render(c); return bmp;
    }
    private static byte[] ReadPixel(Bitmap bitmap, int x, int y)
    {
        var bytes = new byte[4];
        var ptr = System.Runtime.InteropServices.Marshal.AllocHGlobal(4);
        try {bitmap.CopyPixels(new PixelRect(x,y,1,1),ptr,4,4); System.Runtime.InteropServices.Marshal.Copy(ptr,bytes,0,4); return bytes;}
        finally {System.Runtime.InteropServices.Marshal.FreeHGlobal(ptr);}
    }
}
