using System.Diagnostics;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BMachine.UI.Models;
using BMachine.UI.RegressionTests;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.CompactPixelTests;

public class TrelloDragMotionCaptureTests
{
    [AvaloniaTheory]
    [InlineData("Editing")][InlineData("Revision")][InlineData("Late")]
    public async Task RenderSyntheticReorderAndCancel(string kind)
    {
        var theme = await TestLicensedSakuga.CreateThemeAsync();
        await theme.SetApplicationStyleAsync("Sakuga", false);
        var db = new FakeDatabase();
        (BaseTrelloListViewModel vm, UserControl view) pair = kind switch {
            "Editing" => (new EditingCardListViewModel(db), new EditingCardListView()),
            "Revision" => (new RevisionCardListViewModel(db), new RevisionCardListView()),
            _ => (new LateCardListViewModel(db), new LateCardListView()) };
        var (vm,view) = pair;
        view.Resources["BoolToColorConverter"] = new BMachine.UI.Converters.BoolToColorConverter(); view.DataContext = vm;
        foreach (var name in new[]{"A - Storyboards", "B - Pencil pass", "C - Color pass", "D - Delivery"})
            vm.Cards.Add(new TrelloCard { Id = name[..1], Name = name, Pos = 1000 * (1+vm.Cards.Count) });
        var card = vm.Cards[0];
        var w = new Window { Content = view, Width=460, Height=450 };
        var dir = Environment.GetEnvironmentVariable("BMACHINE_DRAG_TRACE");
        dir = dir is null ? null : Directory.CreateDirectory(Path.Combine(dir,kind)).FullName;
        try {
            w.Show(); w.UpdateLayout(); Dispatcher.UIThread.RunJobs();
            Border Row(TrelloCard c) => view.GetVisualDescendants().OfType<Border>().Single(b => b.Name=="CardContainer" && ReferenceEquals(b.DataContext,c));
            Point Center(Border b) => b.TranslatePoint(new Point(b.Bounds.Width/2,b.Bounds.Height/2),w)!.Value;
            var p=Center(Row(card)); var end=Center(Row(vm.Cards[3])) + new Vector(0,5);
            var ghost=view.FindControl<Border>("Part_DragGhost")!;
            var trace = new List<object>(); var watch=Stopwatch.StartNew();
            void Capture(string phase,Point pointer) {
                w.UpdateLayout(); Dispatcher.UIThread.RunJobs();
                using var frame = w.CaptureRenderedFrame(); Assert.NotNull(frame);
                if(dir!=null) frame!.Save(Path.Combine(dir,$"{trace.Count:D2}-{phase}.png"));
                var g=Center(ghost); var row=Center(Row(card));
                trace.Add(new {phase,ms=watch.Elapsed.TotalMilliseconds,x=pointer.X,y=pointer.Y,visible=ghost.IsEffectivelyVisible,gx=g.X,gy=g.Y,rowY=row.Y,index=vm.Cards.IndexOf(card)});
            }
            Capture("idle",p); w.MouseDown(p,MouseButton.Left);
            double? firstY=null, lastY=null;
            for(int i=1;i<=12;i++) {
                var q=p+(end-p)*(i/12.0); w.MouseMove(q,RawInputModifiers.LeftMouseButton);
                await Task.Delay(17); Capture("drag",q);
                if(ghost.IsVisible){ firstY??=Center(ghost).Y; lastY=Center(ghost).Y; }
            }
            Assert.True(ghost.IsVisible); Assert.Same(card,vm.Cards[3]);
            await Task.Delay(130); Capture("held",end);
            var heldCenter=Center(ghost);
            Avalonia.Media.Imaging.RenderTargetBitmap Raster() {
                var bitmap=new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize((int)w.Bounds.Width,(int)w.Bounds.Height));
                bitmap.Render(w); return bitmap;
            }
            using var withGhost=Raster();
            var previousOpacity=ghost.Opacity; ghost.Opacity=0;
            using var withoutGhost=Raster();
            ghost.Opacity=previousOpacity;
            using var a=new MemoryStream(); using var b=new MemoryStream();
            withGhost.Save(a); withoutGhost.Save(b); a.Position=b.Position=0;
            using var visible=SkiaSharp.SKBitmap.Decode(a); using var hidden=SkiaSharp.SKBitmap.Decode(b);
            var differences=0;
            for(int y=Math.Max(0,(int)end.Y-25);y<Math.Min(visible.Height,(int)end.Y+25);y++)
                for(int x=10;x<visible.Width-10;x++) if(visible.GetPixel(x,y)!=hidden.GetPixel(x,y)) differences++;
            if(dir!=null){withoutGhost.Save(Path.Combine(dir,"masked.png"));File.WriteAllText(Path.Combine(dir,"ghost-pixels.txt"),differences.ToString());}
            w.KeyPressQwerty(PhysicalKey.Escape,RawInputModifiers.None); w.KeyReleaseQwerty(PhysicalKey.Escape,RawInputModifiers.None);
            w.MouseUp(end,MouseButton.Left); Capture("cancel",end);
            if(dir!=null) File.WriteAllText(Path.Combine(dir,"trace.json"),JsonSerializer.Serialize(trace));
            Assert.Same(card,vm.Cards[0]); Assert.False(ghost.IsVisible); Assert.True(lastY-firstY>(end.Y-p.Y)/2);
            Assert.True(Math.Abs(heldCenter.X-end.X)<30 && Math.Abs(heldCenter.Y-end.Y)<30,$"Held ghost {heldCenter} must track pointer {end}.");
            Assert.True(differences>200,$"Ghost contributed only {differences} pixels near the held pointer.");
        } finally { w.Close(); await theme.SetApplicationStyleAsync("Default",false); }
    }
}
