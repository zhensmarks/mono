using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using BMachine.UI.Controls;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

using BMachine.UI.RegressionTests;
using Avalonia.Markup.Xaml.Styling;

namespace BMachine.UI.AvatarPixelTests;
public class SakugaTravelTests
{
    private static async Task WithTheme(Func<Window,Task> run, string mode = "Full", bool reduced = false)
    {
        var theme = await TestLicensedSakuga.CreateThemeAsync();
        await theme.SetApplicationStyleAsync("Sakuga", false);
        Application.Current!.Resources["SakugaMotion"] = mode;
        Application.Current.Resources["SakugaReducedMotion"] = reduced;
        var styles = new StyleInclude(new Uri("avares://BMachine.UI/")) { Source = new Uri("avares://BMachine.UI/Styles/SakugaControls.axaml") };
        Application.Current.Styles.Add(styles);
        var previous = Environment.GetEnvironmentVariable("BMACHINE_APPDATA_ROOT");
        var isolated = Directory.CreateTempSubdirectory("bmachine-travel-");
        Environment.SetEnvironmentVariable("BMACHINE_APPDATA_ROOT",isolated.FullName);
        var w = new Window { Width = 680, Height = 600 };
        try { await run(w); }
        finally { w.Close(); Environment.SetEnvironmentVariable("BMACHINE_APPDATA_ROOT",previous); isolated.Delete(true); Application.Current.Styles.Remove(styles); await theme.SetApplicationStyleAsync("Default", false); Application.Current.Resources["SakugaReducedMotion"] = false; }
    }
    private static void Advance(SakugaTravel fx, double elapsed) => typeof(SakugaTravel).GetMethod("Advance", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(fx,new object[]{elapsed});
    private static void Flush(Window w) { for(int i=0;i<3;i++) { Avalonia.Threading.Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); } }
    private static void Show(Window w, Control view) { w.Content = view; w.Show(); Flush(w); }
    private static Point Center(Control c, Window w) => c.TranslatePoint(new Rect(c.Bounds.Size).Center,w)!.Value;
    private static SakugaTravel? Travel(Control c) => AdornerLayer.GetAdornerLayer(c)?.Children.OfType<SakugaTravel>().SingleOrDefault();
    private static byte[] Frame(Visual root, string label)
    {
        using var frame = new RenderTargetBitmap(new PixelSize((int)Math.Ceiling(root.Bounds.Width),(int)Math.Ceiling(root.Bounds.Height)));
        frame.Render(root); using var ms = new MemoryStream(); frame.Save(ms); var png = ms.ToArray();
        if (Environment.GetEnvironmentVariable("BMACHINE_TRAVEL_EVIDENCE") is { Length: >0 } dir) { Directory.CreateDirectory(dir); File.WriteAllBytes(Path.Combine(dir,label+".png"), png); }
        return png;
    }
    private static void PaintDiff(Visual root, SakugaTravel fx, string name, Rect region)
    {
        Assert.False(fx.IsHitTestVisible); var with = Frame(root, name); fx.Opacity = 0;
        try
        {
            using var on = SkiaSharp.SKBitmap.Decode(with);
            using var off = SkiaSharp.SKBitmap.Decode(Frame(root, name+"-without"));
            int changed = 0;
            for (int y=Math.Max(0,(int)region.Y); y<Math.Min(on.Height,region.Bottom); y++)
                for (int x=Math.Max(0,(int)region.X); x<Math.Min(on.Width,region.Right); x++)
                    if (on.GetPixel(x,y) != off.GetPixel(x,y)) changed++;
            Assert.True(changed >= 10, $"{name}: only {changed} changed pixels in production control region {region}");
        } finally { fx.Opacity = 1; }
    }
    [AvaloniaTheory]
    [InlineData("Full",false,true)] [InlineData("Lite",false,false)] [InlineData("Full",true,false)] [InlineData("Off",false,false)]
    public Task ExplorerContentZoomDragRetainsBoundValueAndThumb(string mode, bool reduced, bool paints) => WithTheme(w =>
    {
        var vm = new ExplorerSettingsViewModel(new FakeDatabase()) { ContentZoom = 100 };
        var view = new ExplorerSettingsView { DataContext = vm }; Show(w,view);
        var s = view.GetVisualDescendants().OfType<Slider>().Single(); var thumb = s.GetVisualDescendants().OfType<Thumb>().Single();
        Assert.Equal("%",SakugaTravel.GetUnit(s)); thumb.Opacity = .8; var a = Center(thumb,w); var b = a + new Vector(85,0);
        w.MouseDown(a,MouseButton.Left); w.MouseMove(b); w.UpdateLayout();
        Assert.Equal(s.Value,vm.ContentZoom); Assert.True(vm.ContentZoom > 100);
        if (paints) { var fx = Assert.IsType<SakugaTravel>(Travel(s)); Assert.Equal(0,thumb.Opacity); Advance(fx,.035); PaintDiff(w,fx,"zoom-drag",new Rect(a.X - 24, a.Y - 48, b.X - a.X + 48, 48)); }
        else Assert.Null(Travel(s));
        w.MouseUp(b,MouseButton.Left); Assert.Null(Travel(s)); Assert.Equal(.8,thumb.Opacity);
        return Task.CompletedTask;
    }, mode, reduced);
    [AvaloniaTheory]
    [InlineData(true)] [InlineData(false)]
    public Task HeldSliderRestoresUnderlyingOpacityWhenPolicyOrStyleChanges(bool reduced) => WithTheme(w =>
    {
        var view = new ExplorerSettingsView { DataContext = new ExplorerSettingsViewModel(new FakeDatabase()) }; Show(w,view);
        var s = view.GetVisualDescendants().OfType<Slider>().Single(); var thumb = s.GetVisualDescendants().OfType<Thumb>().Single();
        var pt = Center(thumb,w); w.MouseDown(pt,MouseButton.Left);
        var fx = Assert.IsType<SakugaTravel>(Travel(s)); Advance(fx,.1); // settled hold has no more frames
        thumb.Opacity = .63; Assert.Equal(0,thumb.Opacity);
        Application.Current!.Resources[reduced ? "SakugaReducedMotion" : "SakugaEnabled"] = reduced;
        Flush(w); Assert.Null(Travel(s)); Assert.Equal(.63,thumb.Opacity); w.MouseUp(pt,MouseButton.Left);
        return Task.CompletedTask;
    });
    [AvaloniaFact]
    public Task LeaderboardMonthlySelectionTravelsAndBrakes() => WithTheme(async w =>
    {
        var vm = new PointLeaderboardViewModel(new FakeDatabase()); var view = new LeaderboardView { DataContext=vm }; Show(w,view);
        var tab = view.GetVisualDescendants().OfType<RadioButton>().Last(); var pt = Center(tab,w);
        w.MouseDown(pt,MouseButton.Left); w.MouseUp(pt,MouseButton.Left); w.UpdateLayout();
        Assert.Equal(1,vm.SelectedTab); var fx = Assert.IsType<SakugaTravel>(Travel(tab));
        Advance(fx,.1); PaintDiff(w,fx,"monthly-afterimages",new Rect(tab.TranslatePoint(default,w)!.Value,tab.Bounds.Size)); await Task.Delay(110); Advance(fx,.20);
        Assert.Equal("kyu", AdornerLayer.GetAdornerLayer(tab)!.Children.OfType<SakugaFxHost>().Single().LastWord);
        PaintDiff(w,fx,"monthly-brake",new Rect(tab.TranslatePoint(default,w)!.Value,tab.Bounds.Size).Inflate(6)); Advance(fx,.405); Assert.Null(Travel(tab));
    });
    [AvaloniaFact]
    public Task DocChipClickSlidesWithoutChangingChipBounds() => WithTheme(w =>
    {
        var vm = (DashboardViewModel)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(DashboardViewModel));
        vm.BatchVM = new BatchViewModel(null,null); vm.BatchVM.AddDocTabCommand.Execute(null);
        var view = new DocPanelView { DataContext=vm }; Show(w,view);
        var chip = view.GetVisualDescendants().OfType<Border>().First(b=>b.Classes.Contains("docChip") && b.DataContext is BatchViewModel.DocTabItem { IsActive:false });
        var pt=Center(chip,w); var bounds=chip.Bounds; w.MouseDown(pt,MouseButton.Left); w.MouseUp(pt,MouseButton.Left); w.UpdateLayout();
        Assert.Same(chip.DataContext,vm.BatchVM.ActiveDocTab); Assert.Equal(bounds,chip.Bounds);
        var fx=Assert.IsType<SakugaTravel>(Travel(chip)); Advance(fx,.08); PaintDiff(w,fx,"doc-slide",new Rect(chip.TranslatePoint(default,w)!.Value,chip.Bounds.Size).Inflate(12));
        return Task.CompletedTask;
    });
    [AvaloniaFact]
    public Task ForjaNativeContextMenuRollsWithoutDelayingClose() => WithTheme(w =>
    {
        var view=new ForjaRegulerView(); Show(w,view); var target=view.GetVisualDescendants().OfType<StackPanel>().First(x=>x.ContextMenu!=null);
        var menu=target.ContextMenu!; menu.Open(target); Flush(w); Assert.True(menu.IsOpen);
        var fx=Assert.IsType<SakugaTravel>(Travel(menu)); Advance(fx,.15); var root=TopLevel.GetTopLevel(menu)!; PaintDiff(root,fx,"forja-roll",new Rect(menu.TranslatePoint(default,root)!.Value,menu.Bounds.Size));
        menu.Close(); Assert.False(menu.IsOpen); Assert.Null(fx.GetVisualRoot()); return Task.CompletedTask;
    });
}