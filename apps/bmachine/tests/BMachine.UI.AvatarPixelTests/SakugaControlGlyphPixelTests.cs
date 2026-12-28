using System.Xml.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using BMachine.UI.Controls;
using Xunit;

namespace BMachine.UI.AvatarPixelTests;

public class SakugaControlGlyphPixelTests
{
    [AvaloniaTheory]
    [InlineData("don")][InlineData("zuza")][InlineData("kachi")][InlineData("shupa")][InlineData("patapata")]
    [InlineData("pachin")][InlineData("bashi")][InlineData("supa")][InlineData("shu")][InlineData("basa")]
    public void ActualHostDrawIncludesRasterOfOriginalBrushPath(string word)
    {
        var resources=Application.Current!.Resources;
        resources["SakugaEnabled"]=true; resources["SakugaMotion"]="Full"; resources["SakugaReducedMotion"]=false;
        var host=new SakugaFxHost(); var window=new Window { Content=host, Width=240,Height=160 };
        try {
            window.Show(); window.UpdateLayout(); Assert.True(host.TriggerWord(new Point(120,80),false,word));
            var drawing=new DrawingGroup(); using(var dc=drawing.Open()) host.Render(dc);
            // Extract the actual glyph drawing, not the burst, dust, or shadow around it.
            var glyph=Assert.Single(GeometryDrawings(drawing),g=>g.Geometry?.Bounds.Width>400).Geometry!;
            using var stream=AssetLoader.Open(new Uri($"avares://BMachine.UI/Assets/Sakuga/sfx/web/{word}.svg"));
            var path=XDocument.Load(stream).Descendants().Single(e=>e.Name.LocalName=="path");
            var expected=Geometry.Parse(path.Attribute("d")!.Value);
            var actual=Raster(glyph); Assert.Contains(actual,x=>x>200); Assert.Equal(Raster(expected),actual);
        } finally { window.Close(); resources["SakugaEnabled"]=false; }
    }
    private static IEnumerable<GeometryDrawing> GeometryDrawings(DrawingGroup group)
    {
        foreach(var draw in group.Children) {
            if(draw is GeometryDrawing geom) yield return geom;
            else if(draw is DrawingGroup sub) foreach(var child in GeometryDrawings(sub)) yield return child;
        }
    }
    private static byte[] Raster(Geometry geometry)
    {
        var path=new Avalonia.Controls.Shapes.Path { Data=geometry, Fill=Brushes.White, Stretch=Stretch.Uniform, Width=96,Height=64 };
        path.Measure(new Size(96,64)); path.Arrange(new Rect(0,0,96,64));
        using var bmp=new RenderTargetBitmap(new PixelSize(96,64)); bmp.Render(path);
        using var stream=new MemoryStream(); bmp.Save(stream); stream.Position=0;
        using var image=new ImageMagick.MagickImage(stream); using var pixels=image.GetPixelsUnsafe();
        return pixels.ToByteArray(ImageMagick.PixelMapping.BGRA)!;
    }
}
