using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using BMachine.UI.Controls;
using BMachine.UI.Services;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using BMachine.UI.Views.Dialogs;
using Xunit;

namespace BMachine.UI.AvatarPixelTests;

public class SakugaSurfacePixelTests
{
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void CompactBatchAndUpdatePaintActualSurfaces(bool light)
    {
        var res=Application.Current!.Resources;
        var vm=(DashboardViewModel)RuntimeHelpers.GetUninitializedObject(typeof(DashboardViewModel));
        vm.LogItems=new(); vm.BatchVM=new BatchViewModel(null,null); vm.IsBatchVisible=true; vm.SelectedTabIndex=1;
        var view=new DashboardView {DataContext=vm};
        foreach (var text in view.GetLogicalDescendants().OfType<TextBlock>()) text.FontFamily=FontFamily.Default;
        var host=new Window { Width=520, Height=340, Content=view };
        var dialog=new UpdateDialogWindow { Width=340, DataContext=new {
            CurrentVersion="1.0", LatestVersion="1.1", UpdateSizeText="12 MB",
            UpdateNoteItems=Array.Empty<BMachine.UI.Models.UpdateNoteItem>()
        } };
        foreach (var pair in ApplicationAppearance.SakugaTokens(light)) {host.Resources[pair.Key]=pair.Value;dialog.Resources[pair.Key]=pair.Value;}
        try
        {
            res["SakugaEnabled"]=false; res["SakugaMotion"]="Full"; res["SakugaReducedMotion"]=true;
            host.Show(); Flush(host); var zone=view.FindControl<Border>("BatchDropZone")!;
            Assert.True(zone.IsEffectivelyVisible); Assert.True(DragDrop.GetAllowDrop(zone)); var rect=zone.Bounds;
            var before=Render(zone); res["SakugaEnabled"]=true; Flush(host);
            Assert.Equal(rect,zone.Bounds); Assert.Equal("Crater",SakugaSurfaceArt.GetKind(zone));
            var crater=Render(zone); Assert.False(before.SequenceEqual(crater));
            _=dialog.ShowDialog(host); Flush(dialog);
            var surface=Assert.IsType<Border>(dialog.Content); Assert.Equal("Dialog",SakugaSurfaceArt.GetKind(surface));
            var ink=Render(dialog); res["SakugaEnabled"]=false; Flush(dialog);
            Assert.False(Render(dialog).SequenceEqual(ink));
            if(Environment.GetEnvironmentVariable("BMACHINE_SURFACE_SHOTS") is {Length:>0} dir)
            {
                Directory.CreateDirectory(dir); var mode=light?"light":"dark";
                File.WriteAllBytes(Path.Combine(dir,$"batch-{mode}.png"),crater);
                File.WriteAllBytes(Path.Combine(dir,$"update-{mode}.png"),ink);
            }
        }
        finally {dialog.Close();host.Close();res["SakugaEnabled"]=false;res["SakugaReducedMotion"]=false;}
    }
    private static void Flush(Window w) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); Dispatcher.UIThread.RunJobs(); }
    private static byte[] Render(Control c)
    {
        using var bmp=new RenderTargetBitmap(new PixelSize((int)Math.Ceiling(c.Bounds.Width),(int)Math.Ceiling(c.Bounds.Height)));
        bmp.Render(c); using var stream=new MemoryStream(); bmp.Save(stream); return stream.ToArray();
    }
}
