using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using BMachine.UI.Controls;
using Xunit;

namespace BMachine.UI.AvatarPixelTests;

public class SurfaceCompositionPixelTests
{
    [AvaloniaFact]
    public void CompositorPaintsEntireSheetAfterInitialMountAndResize()
    {
        var face = new Border { IsVisible = false, Width = 300, Height = 220, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
        face.Resources["SakugaPaperBrush"] = Brushes.White;
        SakugaSurfaceArt.SetKind(face, "Overlay");
        var cacheProbe = new Border { Width = 8, Height = 8 };
        var panel = new Grid { Children = { face, cacheProbe } };
        var window = new Window { Width = 520, Height = 340, Background = Brushes.Magenta, Content = panel };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs(); window.UpdateLayout();
            // Native DrawingBrush caches content on its first compositor reference. Exercise
            // first-reference-before-layout deterministically, without a Win32 window.
            cacheProbe.Background = face.Background;
            for(int i=0;i<4;i++) { Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
            cacheProbe.IsVisible = false;
            face.IsVisible = true;
            foreach (var size in new[] { new Size(300,220), new Size(240,180), new Size(380,280) })
            {
                face.Width = size.Width; face.Height = size.Height;
                face.Resources["SakugaPaperBrush"] = Brushes.Lime;
                for(int i=0;i<4;i++) { Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
                using var frame = window.CaptureRenderedFrame();
                Assert.NotNull(frame);
                var bytes = new byte[frame.PixelSize.Width * frame.PixelSize.Height * 4];
                var pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
                try { frame.CopyPixels(new PixelRect(frame.PixelSize), pin.AddrOfPinnedObject(), bytes.Length, frame.PixelSize.Width*4); }
                finally { pin.Free(); }
                int exposed = 0;
                for(int y=3;y<(int)size.Height-3;y++)
                    for(int x=3;x<(int)size.Width-3;x++)
                    {
                        int p=(y*frame.PixelSize.Width+x)*4;
                        if(bytes[p]>245 && bytes[p+1]<10 && bytes[p+2]>245) exposed++;
                    }
                var dir = Environment.GetEnvironmentVariable("BMACHINE_SURFACE_COMPOSITION_SHOTS");
                if(!string.IsNullOrEmpty(dir)) { Directory.CreateDirectory(dir); frame.Save(Path.Combine(dir,$"composition-{size.Width}x{size.Height}.png")); }
                Assert.True(exposed == 0, $"Native compositor exposed {exposed} interior pixels at {size}");
            }
        }
        finally { window.Close(); }
    }
}
