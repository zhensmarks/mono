using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using BMachine.UI.Controls;
using BMachine.UI.Models;
using BMachine.UI.ViewModels;
using CommunityToolkit.Mvvm.Input;
using Avalonia.Headless.XUnit;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class SakugaTrelloWorkflowTests
{
    private static SakugaFxHost? Host(Control c) => AdornerLayer.GetAdornerLayer(c)?.Children.OfType<SakugaFxHost>().SingleOrDefault();

    [AvaloniaTheory]
    [InlineData(false, "Full")]
    [InlineData(true, "Full")]
    [InlineData(false, "Off")]
    public async Task PullDispatchesOnlyOnceOnArmedRelease(bool reduced, string motion)
    {
        var theme = await TestLicensedSakuga.CreateThemeAsync(); await theme.SetApplicationStyleAsync("Sakuga",false);
        Application.Current!.Resources["SakugaMotion"]=motion;
        Application.Current.Resources["SakugaReducedMotion"]=reduced;
        int count=0;
        var header=new TrelloPullHeader { Command=new RelayCommand(()=>count++), VerticalAlignment=Avalonia.Layout.VerticalAlignment.Top };
        var window=new Window { Width=350, Height=240, Content=header };
        try
        {
            window.Show(); SettingsSidebarResizeTests.Flush(window);
            var p=header.TranslatePoint(new Point(70,8),window)!.Value;
            window.MouseDown(p,MouseButton.Left); window.MouseMove(p+new Vector(0,24)); window.MouseUp(p+new Vector(0,24),MouseButton.Left);
            Assert.Equal(0,count); Assert.Null(Host(header));
            window.MouseDown(p,MouseButton.Left);
            for(int y=2;y<70;y+=2) window.MouseMove(p+new Vector(0,y));
            Assert.Null(Host(header)); Assert.Equal(0,count);
            window.MouseUp(p+new Vector(0,70),MouseButton.Left);
            Assert.Equal(1,count); Assert.Null(Host(header));
            Assert.Equal(18,header.Height);
            window.MouseMove(p); Assert.Equal(1,count);
            // The compact header owns feedback now; no window-wide lettering/splash,
            // and a request alone must never fabricate a busy/completed backend state.
            Assert.False(header.IsRefreshing); Assert.False(header.IsScheduled);
            Assert.Empty(AdornerLayer.GetAdornerLayer(header)!.Children.OfType<TrelloSakugaBeat>());
        }
        finally { window.Close(); Application.Current.Resources["SakugaReducedMotion"]=false; await theme.SetApplicationStyleAsync("Default",false); }
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ComposerEnterAndButtonUseOneLaunchAndTheBoundSend(bool keyboard)
    {
        var theme=await TestLicensedSakuga.CreateThemeAsync(); await theme.SetApplicationStyleAsync("Sakuga",false);
        Application.Current!.Resources["SakugaMotion"]="Full";
        var vm=new EditingCardListViewModel(new FakeDatabase()) { SelectedCard=new TrelloCard {Id="test"}, NewCommentText="example" };
        var window=new CommentWindow { DataContext=vm, Width=600, Height=620 };
        try
        {
            window.Show(); SettingsSidebarResizeTests.Flush(window);
            var box=window.FindControl<TextBox>("Part_CommentTextBox")!;
            var button=window.FindControl<TrelloLaunchButton>("Part_LaunchComment")!;
            Assert.Same(vm.SendCommentCommand,button.Command);
            int clicks=0; button.Click+=(_,_)=>clicks++;
            if(keyboard) { box.Focus(); window.KeyPress(Key.Enter,RawInputModifiers.None); window.KeyRelease(Key.Enter,RawInputModifiers.None); }
            else { var p=button.TranslatePoint(new Point(12,12),window)!.Value; window.MouseDown(p,MouseButton.Left); window.MouseUp(p,MouseButton.Left); }
            Assert.Equal(1,clicks); Assert.Equal("",vm.NewCommentText); Assert.Equal("doon",Host(button)?.LastWord);
            Assert.False(SakugaInteraction.GetEnabled(button));
        }
        finally { window.Close(); await theme.SetApplicationStyleAsync("Default",false); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SortDragLocksOnlyOnCommittedNewSlot(bool cancel)
    {
        var theme=await TestLicensedSakuga.CreateThemeAsync(); await theme.SetApplicationStyleAsync("Sakuga",false);
        Application.Current!.Resources["SakugaMotion"]="Full";
        var vm=new EditingCardListViewModel(new FakeDatabase());
        var first=new TrelloCard { Id="test1", Name="First", Pos=1000 }; vm.Cards.Add(first);
        vm.Cards.Add(new TrelloCard { Id="test2",Name="Second",Pos=2000 });
        var view=new EditingCardListView { DataContext=vm };
        view.Resources["BoolToColorConverter"]=new BMachine.UI.Converters.BoolToColorConverter();
        var window=new Window { Content=view,Width=500,Height=320 };
        try
        {
            window.Show(); SettingsSidebarResizeTests.Flush(window);
            var cards=view.GetVisualDescendants().OfType<Border>().Where(b=>b.Name=="CardContainer").ToArray();
            var p=cards[0].TranslatePoint(new Point(70,24),window)!.Value;
            var dest=cards[1].TranslatePoint(new Point(70,cards[1].Bounds.Height-4),window)!.Value;
            Assert.Same(first, cards[0].DataContext);
            var hit=window.InputHitTest(p) as Visual;
            Assert.True(hit!=null && hit.GetSelfAndVisualAncestors().Contains(cards[0]),$"start {p}, dest {dest}, hit {hit}, bounds {cards[0].Bounds}");
            window.MouseDown(p,MouseButton.Left);
            window.MouseMove(p+new Vector(0,8),RawInputModifiers.LeftMouseButton);
            var ghost = view.FindControl<TrelloDragGhost>("Part_DragGhost")!;
            Assert.True(ghost.IsVisible, "drag must survive capture transfer from card button to list");
            var pose = Assert.IsType<TransformGroup>(ghost.RenderTransform);
            var angle = Assert.Single(pose.Children.OfType<RotateTransform>());
            var lift = pose.Children.OfType<TranslateTransform>().First();
            ghost.Advance(34);
            Assert.InRange(angle.Angle, -4.1, -0.1);
            Assert.InRange(lift.Y, -7.9, -0.1);
            ghost.Advance(460);
            Assert.Equal(-4.2, angle.Angle);
            Assert.Equal(-8, lift.Y);
            for(double y=p.Y+7;y<dest.Y;y+=6) window.MouseMove(new Point(p.X,y),RawInputModifiers.LeftMouseButton);
            window.MouseMove(dest,RawInputModifiers.LeftMouseButton); Assert.Null(Host(view));
            if (cancel)
            {
                window.KeyPress(Key.Escape,RawInputModifiers.None);
                window.KeyRelease(Key.Escape,RawInputModifiers.None);
                window.MouseUp(dest,MouseButton.Left);
                Assert.Same(first,vm.Cards[0]); Assert.Equal(1000,first.Pos); Assert.Null(Host(view));
                return;
            }
            window.MouseUp(dest,MouseButton.Left);
            Assert.Same(first,vm.Cards[1]); Assert.Equal(12000,first.Pos);
            Assert.Equal("gachan",Host(view)?.LastWord);
        }
        finally { window.Close(); await theme.SetApplicationStyleAsync("Default",false); }
    }

    [AvaloniaFact]
    public async Task UnifiedListHasDedicatedPullHeaderAndKeepsBothRefreshButtons()
    {
        var db = new FakeDatabase();
        var theme = new BMachine.UI.Services.ThemeService(db);
        await theme.SetApplicationStyleAsync("Sakuga", false); // unlicensed request must not expose the grip
        var vm = new UnifiedTrelloViewModel(db,new EditingCardListViewModel(db),new RevisionCardListViewModel(db),new LateCardListViewModel(db));
        var view = new UnifiedTrelloView { DataContext=vm };
        var window=new Window {Content=view, Width=950,Height=620};
        try
        {
            // Verify bound production controls without measuring the app-only Inter typeface.
            window.ApplyTemplate();
            var header=view.FindControl<TrelloPullHeader>("Part_PullHeader")!;
            Assert.False(header.IsVisible);
            Assert.Same(vm.RefreshActiveListCommand,header.Command);
            Assert.Same(vm.RefreshActiveListCommand,view.FindControl<Button>("Part_TopRefresh")!.Command);
            Assert.Same(vm.RefreshActiveListCommand,view.FindControl<Button>("Part_BottomRefresh")!.Command);
        }
        finally { window.Close(); await theme.SetApplicationStyleAsync("Default", false); }
    }
}
