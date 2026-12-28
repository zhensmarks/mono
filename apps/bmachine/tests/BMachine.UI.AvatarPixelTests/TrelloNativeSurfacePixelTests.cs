using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Avalonia.Headless.XUnit;
using BMachine.UI.Views;
using BMachine.UI.Models;
using BMachine.UI.ViewModels;
using BMachine.UI.RegressionTests;
using Xunit;

namespace BMachine.UI.AvatarPixelTests;

public class TrelloNativeSurfacePixelTests
{
    static void Flush(Window w) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); Dispatcher.UIThread.RunJobs(); }
    static void Save(Control c, string name)
    {
        var folder = Environment.GetEnvironmentVariable("BMACHINE_TRELLO_EVIDENCE") ?? Path.Combine(AppContext.BaseDirectory,"trello-evidence");
        Directory.CreateDirectory(folder);
        using var bmp = new RenderTargetBitmap(new PixelSize((int)Math.Ceiling(c.Bounds.Width),(int)Math.Ceiling(c.Bounds.Height)));
        bmp.Render(c); bmp.Save(Path.Combine(folder,name+".png"));
        using var bytes = new MemoryStream(); bmp.Save(bytes);
        Assert.True(bytes.Length > 1000, "Skia must paint populated production controls");
    }
    static StyleInclude Faces() => new(new Uri("avares://BMachine.UI/")) {Source=new Uri("avares://BMachine.UI/Styles/SakugaControls.axaml")};

    [AvaloniaTheory]
    [InlineData(false)][InlineData(true)]
    public async Task ProductionComposerHasFullWidthDraftAndNativeLaunchFace(bool light)
    {
        var theme=await TestLicensedSakuga.CreateThemeAsync();
        theme.SetTheme(light?BMachine.SDK.ThemeVariantType.Light:BMachine.SDK.ThemeVariantType.Dark);
        await theme.SetApplicationStyleAsync("Sakuga",false);
        Application.Current!.Resources["SakugaMotion"]="Off";
        var vm=new EditingCardListViewModel(new FakeDatabase()) {SelectedCard=new TrelloCard {Id="synthetic",Name="Synthetic production comment: gyp ÅÉ"},NewCommentText="Full width draft: gyp ÅÉ — no real Trello data"};
        vm.Comments.Add(new TrelloComment {Id="synthetic-comment",MemberCreatorName="Synthetic extremely long author name gyp ÅÉ", Text="Synthetic wrapped production comment gyp ÅÉ",EditText="Synthetic editable comment",IsMine=true,IsEditing=true,Date=new DateTime(2026,12,22)});
        var w=new CommentWindow {DataContext=vm,Width=340,Height=520}; w.Styles.Add(Faces());
        try {
            w.Show(); Flush(w);
            var input=w.FindControl<TextBox>("Part_CommentTextBox")!;
            var launch=w.FindControl<TrelloLaunchButton>("Part_LaunchComment")!;
            Save(w,light?"comments-light":"comments-dark");
            Assert.Null(input.InnerLeftContent); Assert.Null(input.InnerRightContent);
            var save=w.GetVisualDescendants().OfType<Button>().Single(b=>Equals(b.Content,"Save"));
            var cancel=w.GetVisualDescendants().OfType<Button>().Single(b=>Equals(b.Content,"Cancel"));
            Assert.Contains("primary",save.Classes); Assert.Contains("secondary",cancel.Classes);
            var author=w.GetVisualDescendants().OfType<TextBlock>().Single(t=>t.Text=="Synthetic extremely long author name gyp ÅÉ");
            Assert.True(author.Bounds.Width<280,"Author must be constrained alongside native edit actions");
            // Beam owns one outline around the whole row, not a second outline on the draft.
            var frame=Assert.Single(w.GetVisualDescendants().OfType<TrelloComposerFrame>());
            Assert.Equal(new Thickness(2),frame.BorderThickness);
            Assert.Equal(new Thickness(0),input.BorderThickness);
            Assert.Same(frame, input.GetVisualAncestors().OfType<TrelloComposerFrame>().Single());
            Assert.Same(frame, launch.GetVisualAncestors().OfType<TrelloComposerFrame>().Single());
            var actions=Assert.IsType<Grid>(frame.Child).Children.OfType<Button>().ToArray();
            Assert.Equal(3,actions.Length); // native attachment, preset and permanently present Send
            var interior=new Rect(frame.Bounds.Size).Deflate(frame.BorderThickness + frame.Padding);
            foreach(var control in actions.Cast<Control>().Prepend(input))
            {
                Assert.True(control.IsVisible);
                foreach(var corner in new[]{new Point(0,0),new Point(control.Bounds.Width,0),new Point(0,control.Bounds.Height),new Point(control.Bounds.Width,control.Bounds.Height)})
                {
                    var local=control.TranslatePoint(corner,frame)!.Value;
                    Assert.InRange(local.X,interior.Left-0.1,interior.Right+0.1);
                    Assert.InRange(local.Y,interior.Top-0.1,interior.Bottom+0.1);
                    var screen=control.TranslatePoint(corner,w)!.Value;
                    Assert.InRange(screen.X,0,w.Bounds.Width);
                    Assert.InRange(screen.Y,0,w.Bounds.Height);
                }
            }
            Assert.Contains("primary",launch.Classes);
            Assert.Same(vm.SendCommentCommand,launch.Command);
            Assert.True(input.Bounds.Width>=160, $"Compact inline actions must retain usable draft width: {input.Bounds}");
            Assert.True(input.FontSize>=13,"The draft must remain readable, not scaled to satisfy containment");
            Assert.Equal(TextWrapping.NoWrap,input.TextWrapping);
            Assert.InRange(Math.Abs(input.TranslatePoint(new Point(0,input.Bounds.Height/2), w)!.Value.Y - launch.TranslatePoint(new Point(0,launch.Bounds.Height/2), w)!.Value.Y), 0, 1);
            Assert.True(launch.Bounds.Height>=32);
            // Invoke the production native keyboard route with an inert spy, never a Trello client.
            int sends=0;
            var spy=new { Command=new CommunityToolkit.Mvvm.Input.RelayCommand(()=>sends++) };
            using(var binding=launch.Bind(Button.CommandProperty,new Avalonia.Data.Binding("Command") {Source=spy}))
            {
                Flush(w); input.Focus();
                Avalonia.Headless.HeadlessWindowExtensions.KeyPressQwerty(w,Avalonia.Input.PhysicalKey.Enter,Avalonia.Input.RawInputModifiers.None);
                Avalonia.Headless.HeadlessWindowExtensions.KeyReleaseQwerty(w,Avalonia.Input.PhysicalKey.Enter,Avalonia.Input.RawInputModifiers.None);
                Flush(w); Assert.Equal(1,sends);
                Assert.Equal("Full width draft: gyp ÅÉ — no real Trello data",vm.NewCommentText);
            }
            await theme.SetApplicationStyleAsync("Default",false); Flush(w);
            Assert.Equal(new Thickness(1),input.BorderThickness);
            Assert.Equal("Full width draft: gyp ÅÉ — no real Trello data",vm.NewCommentText);
        } finally {w.Close(); await theme.SetApplicationStyleAsync("Default",false);}
    }

    [AvaloniaTheory]
    [InlineData("Editing")][InlineData("Revision")][InlineData("Late")]
    public async Task PopulatedProductionListAndContextMenuRenderWithoutStealingWidth(string kind)
    {
        var db=new FakeDatabase(); var theme=await TestLicensedSakuga.CreateThemeAsync(db);
        theme.SetTheme(BMachine.SDK.ThemeVariantType.Dark); await theme.SetApplicationStyleAsync("Sakuga",false);
        Application.Current!.Resources["SakugaMotion"]="Off";
        Application.Current.Resources["BoolToColorConverter"]=new BMachine.UI.Converters.BoolToColorConverter();
        BaseTrelloListViewModel vm=kind switch {"Revision"=>new RevisionCardListViewModel(db),"Late"=>new LateCardListViewModel(db),_=>new EditingCardListViewModel(db)};
        Control view=kind switch {"Revision"=>new RevisionCardListView(),"Late"=>new LateCardListView(),_=>new EditingCardListView()};
        for(int i=0;i<3;i++) vm.Cards.Add(new TrelloCard {Id="synthetic-"+i,Name="Synthetic populated "+kind+" card gyp ÅÉ "+i,Pos=1000+i*1000});
        view.DataContext=vm;
        var w=new Window {Content=view,Width=420,Height=320}; w.Styles.Add(Faces());
        ContextMenu? menu=null;
        try {
            w.Show(); for(int i=0;i<3;i++) Flush(w);
            var surfaces=view.GetVisualDescendants().OfType<Border>().Where(b=>b.Name=="CardContainer").ToArray();
            Assert.Equal(3,surfaces.Length);
            foreach(var card in surfaces) Assert.True(card.Bounds.Width>350,$"{kind}: {card.Bounds}");
            Save(w,"list-"+kind.ToLowerInvariant());
            menu=(ContextMenu)typeof(UnifiedTrelloView).Assembly.GetType("BMachine.UI.Views.CardContextMenuHelper")!
                .GetMethod("OpenForCard",System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.Static)!.Invoke(null,new object[]{vm,vm.Cards[0],surfaces[0]})!;
            Flush(w); Assert.True(menu.IsOpen); Assert.True(menu.Bounds.Width>100);
            Save(menu,"menu-"+kind.ToLowerInvariant());
        } finally {menu?.Close();w.Close();await theme.SetApplicationStyleAsync("Default",false);}
    }

    [AvaloniaFact]
    public async Task ProductionMoveSearchRetainsNativeOutlineAndBatchLabelFits()
    {
        var db=new FakeDatabase(); var theme=await TestLicensedSakuga.CreateThemeAsync(db); await theme.SetApplicationStyleAsync("Sakuga",false);
        Application.Current!.Resources["BoolToColorConverter"]=new BMachine.UI.Converters.BoolToColorConverter();
        var editing=new EditingCardListViewModel(db);
        editing.Cards.Add(new TrelloCard {Id="synthetic",Name="Synthetic card — gyp ÅÉ",IsSelected=true});
        var vm=new UnifiedTrelloViewModel(db,editing,new RevisionCardListViewModel(db),new LateCardListViewModel(db));
        var view=new UnifiedTrelloView {DataContext=vm}; view.Resources["BoolToColorConverter"]=new BMachine.UI.Converters.BoolToColorConverter(); var w=new Window {Content=view,Width=950,Height=620}; w.Styles.Add(Faces());
        try {
            w.Show(); Flush(w); Save(w,"board-dark");
            editing.SelectionChangedCommand.Execute(null); Flush(w); Save(w,"selection-dark");
            var acc=view.GetVisualDescendants().OfType<Button>().Single(b=>b.Command==editing.BatchAccCommand);
            Assert.Contains("primary",acc.Classes);
            Assert.True(acc.Height>=32,"24 DIP height minus padding and manga outline clips the label");
            var label=Assert.IsType<TextBlock>(acc.Content);
            Assert.True(label.Bounds.Height>=label.TextLayout.Height,$"label bounds {label.Bounds}, text {label.TextLayout.Height}");
            editing.IsBatchMoveMode=true; Flush(w); Save(w,"move-dark");
            foreach(var name in new[]{"Part_BatchMoveBoardBox","Part_BatchMoveListBox"}) {
                var ac=view.FindControl<AutoCompleteBox>(name)!;
                Assert.Equal((Thickness)ac.FindResource("ApplicationControlOutline")!,ac.BorderThickness);
            }
            editing.AvailableBoards.Add(new TrelloItem {Id="synthetic-board",Name="Synthetic offline board"});
            var boardBox=view.FindControl<AutoCompleteBox>("Part_BatchMoveBoardBox")!;
            boardBox.Text="Synthetic";
            boardBox.IsDropDownOpen=true; Flush(w);
            Assert.True(boardBox.IsDropDownOpen);
            var popup=Assert.Single(boardBox.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.Popup>(),p=>p.IsOpen);
            Assert.NotNull(popup.Child); Save(popup.Child!,"board-suggestions-dark");
            boardBox.IsDropDownOpen=false; Flush(w);
            Assert.Null(editing.SelectedMoveBoard);
            editing.IsBatchMoveMode=false;
            editing.IsAddManualPanelOpen=true; Flush(w);
            var import=view.GetVisualDescendants().OfType<Button>().Single(b=>b.Command==editing.ConfirmAddManualCardCommand);
            var importLabel=import.GetVisualDescendants().OfType<TextBlock>().Single(t=>t.Text=="Import Cards");
            Assert.Equal(import.Foreground,importLabel.Foreground);
            Save(w,"import-dark");
        } finally { w.Close(); await theme.SetApplicationStyleAsync("Default",false); }
    }
}
