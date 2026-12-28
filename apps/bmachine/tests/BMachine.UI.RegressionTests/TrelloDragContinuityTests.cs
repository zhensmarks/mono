using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using BMachine.UI.Models;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;
using Xunit.Abstractions;

namespace BMachine.UI.RegressionTests;

public class TrelloDragContinuityTests(ITestOutputHelper log)
{
    [AvaloniaTheory]
    [InlineData("Editing")][InlineData("Revision")][InlineData("Late")]
    public async Task OffCenterPressTracksThroughThresholdAndRowReversal(string kind)
    {
        var db = new FakeDatabase();
        var theme = await TestLicensedSakuga.CreateThemeAsync(db);
        await theme.SetApplicationStyleAsync("Sakuga", false);
        Application.Current!.Resources["SakugaReducedMotion"] = true;
        BaseTrelloListViewModel vm = kind switch { "Editing" => new EditingCardListViewModel(db), "Late" => new LateCardListViewModel(db), _ => new RevisionCardListViewModel(db) };
        Control view = kind switch { "Editing" => new EditingCardListView(), "Late" => new LateCardListView(), _ => new RevisionCardListView() };
        for (int i=0; i<4; i++) vm.Cards.Add(new TrelloCard { Id=$"fixture-{i}", Name=$"Fixture {i}", Pos=1000*(i+1) });
        view.Resources["BoolToColorConverter"] = new BMachine.UI.Converters.BoolToColorConverter();
        view.DataContext = vm;
        var window = new Window { Content=view, Width=540, Height=430 };
        try
        {
            window.Show(); SettingsSidebarResizeTests.Flush(window);
            var rows = view.GetVisualDescendants().OfType<Border>().Where(b=>b.Name=="CardContainer").ToArray();
            var card = vm.Cards[0];
            var grab = new Point(75, 10);
            var press = rows[0].TranslatePoint(grab, window)!.Value;
            var middle = rows[2].TranslatePoint(new Point(75, rows[2].Bounds.Height/2), window)!.Value;
            var reverse = rows[0].TranslatePoint(new Point(75, 3), window)!.Value;
            var ghost = view.FindControl<TrelloDragGhost>("Part_DragGhost")!;
            var checkbox = rows[0].GetVisualDescendants().OfType<CheckBox>().Single();
            var check = checkbox.TranslatePoint(new Point(checkbox.Bounds.Width/2, checkbox.Bounds.Height/2), window)!.Value;
            window.MouseDown(check, MouseButton.Left); window.MouseUp(check, MouseButton.Left);
            Assert.True(card.IsSelected); Assert.Null(vm.SelectedCard); Assert.False(ghost.IsVisible);
            window.MouseDown(press, MouseButton.Left); window.MouseUp(press, MouseButton.Left);
            Assert.True(vm.IsDetailPanelOpen); Assert.Same(card, vm.SelectedCard);
            vm.CloseDetailPanelCommand.Execute(null); SettingsSidebarResizeTests.Flush(window);
            window.MouseDown(press, MouseButton.Left);
            double maxError = 0;
            void Move(Point p)
            {
                window.MouseMove(p, RawInputModifiers.LeftMouseButton); SettingsSidebarResizeTests.Flush(window);
                Assert.True(ghost.IsVisible);
                var seen = ghost.TranslatePoint(grab, window)!.Value;
                maxError = Math.Max(maxError, ((Vector)(seen-p)).Length);
            }
            Move(press+new Vector(8,1));
            Move(middle+new Vector(0,2));
            int index=vm.Cards.IndexOf(card), flips=0;
            foreach(int dy in new[]{1,-1,0,1,-1,0}) { Move(middle+new Vector(0,dy)); if(vm.Cards.IndexOf(card)!=index) flips++; }
            Move(reverse);
            log.WriteLine($"{kind}: max grab error={maxError:F2} DIP, crossed to {index}, jitter flips={flips}, reversed to {vm.Cards.IndexOf(card)}");
            Assert.Equal(2,index); Assert.Equal(0,flips); Assert.Same(card,vm.Cards[0]);
            Assert.InRange(maxError,0,0.01);
            window.KeyPress(Key.Escape,RawInputModifiers.None); window.MouseUp(reverse,MouseButton.Left);
            Assert.False(ghost.IsVisible); Assert.Null(vm.SelectedCard); Assert.Equal(1000,card.Pos);
        }
        finally { window.Close(); Application.Current.Resources["SakugaReducedMotion"]=false; await theme.SetApplicationStyleAsync("Default",false); }
    }

    [AvaloniaFact]
    public async Task SameFrameTrajectoryHasSameTiltRegardlessOfEventCount()
    {
        var theme=await TestLicensedSakuga.CreateThemeAsync(); await theme.SetApplicationStyleAsync("Sakuga",false);
        Application.Current!.Resources["SakugaMotion"]="Full";
        var sparse=new TrelloDragGhost { Width=160, Height=40 }; var dense=new TrelloDragGhost { Width=160, Height=40 };
        var slow=new TrelloDragGhost { Width=160, Height=40 };
        var window=new Window { Content=new StackPanel { Children={sparse,dense,slow} } };
        try
        {
            window.Show(); SettingsSidebarResizeTests.Flush(window);
            foreach(var ghost in new[]{sparse,dense,slow}) { ghost.Begin(); ghost.Track(default); ghost.Advance(16); }
            static double Angle(TrelloDragGhost g) => ((TransformGroup)g.RenderTransform!).Children.OfType<RotateTransform>().Single().Angle;
            double error=0, down=0, slowDown=0, y=0;
            for(int frame=1;frame<=24;frame++)
            {
                int sign=frame<=12?1:-1;
                for(int eventIndex=1;eventIndex<=8;eventIndex++) dense.Track(new Point(0,y+sign*eventIndex));
                y+=sign*8; sparse.Track(new Point(0,y)); slow.Track(new Point(0,y/2));
                sparse.Advance(16+frame*16); dense.Advance(16+frame*16); slow.Advance(16+frame*16);
                error=Math.Max(error,Math.Abs(Angle(sparse)-Angle(dense)));
                if(frame==12) { down=Angle(dense); slowDown=Angle(slow); }
            }
            log.WriteLine($"1 vs 8 events/frame: max difference {error:F3} degrees, down={down:F3}, half-speed={slowDown:F3}, reversed={Angle(dense):F3}");
            Assert.True(down-slowDown>0.8); Assert.InRange(error,0,.1); Assert.True(down>-3 && Angle(dense)<-5);
            dense.Advance(1100); Assert.Equal(-4.2,Angle(dense));
        }
        finally {window.Close(); await theme.SetApplicationStyleAsync("Default",false);}
    }
}