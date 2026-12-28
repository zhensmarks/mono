using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BMachine.UI.Models;
using BMachine.UI.RegressionTests;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.CompactPixelTests;

public class CompactTrelloInputTests : IDisposable
{
    readonly string? previous = Environment.GetEnvironmentVariable("BMACHINE_APPDATA_ROOT");
    readonly string root = Directory.CreateTempSubdirectory("bm-view-").FullName;
    public CompactTrelloInputTests() => Environment.SetEnvironmentVariable("BMACHINE_APPDATA_ROOT", root);
    public void Dispose() { Environment.SetEnvironmentVariable("BMACHINE_APPDATA_ROOT", previous); Directory.Delete(root,true); }
    static void Flush(Window w) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); Dispatcher.UIThread.RunJobs(); }
    static void Tap(TopLevel w, PhysicalKey key) { w.KeyPressQwerty(key,RawInputModifiers.None); w.KeyReleaseQwerty(key,RawInputModifiers.None); }
    static void Save(Window w, string name)
    {
        if (Environment.GetEnvironmentVariable("BMACHINE_VIEW_EVIDENCE") is not {} dir) return;
        Directory.CreateDirectory(dir);
        using var bmp = new RenderTargetBitmap(new PixelSize((int)w.Bounds.Width,(int)w.Bounds.Height));
        bmp.Render(w); bmp.Save(Path.Combine(dir,name+".png"));
    }
    static (BaseTrelloListViewModel,UserControl) List(string kind)
    {
        var db = new FakeDatabase();
        (BaseTrelloListViewModel, UserControl) pair = kind switch {
            "Editing" => (new EditingCardListViewModel(db),new EditingCardListView()),
            "Revision" => (new RevisionCardListViewModel(db),new RevisionCardListView()),
            _ => (new LateCardListViewModel(db),new LateCardListView()) };
        var (vm,view)=pair;
        view.Resources["BoolToColorConverter"]=new BMachine.UI.Converters.BoolToColorConverter();
        view.DataContext=vm; return (vm,view);
    }
    [AvaloniaTheory]
    [InlineData("Editing")][InlineData("Revision")][InlineData("Late")]
    public async Task LongSeparatorStaysInsideListOnResize(string kind)
    {
        var theme=await TestLicensedSakuga.CreateThemeAsync(); await theme.SetApplicationStyleAsync("Sakuga",false);
        var (vm,view)=List(kind);
        var name="QA separator — "+string.Concat(Enumerable.Repeat("Å日本gyp ",75));
        vm.Cards.Add(new TrelloCard {IsSeparator=true,Name=name}); vm.Cards.Add(new TrelloCard {Id="qa",Name="Synthetic card"});
        var w=new Window {Width=720,Height=450,Content=new LayoutTransformControl {Child=view,LayoutTransform=new ScaleTransform(1.5,1.5)}};
        try { w.Show(); Flush(w); w.Width=288; w.Height=216; Flush(w);
            var label=view.GetVisualDescendants().OfType<TextBlock>().Single(x=>x.Text==name && x.IsEffectivelyVisible);
            Save(w,kind+"-separator");
            var end=label.TranslatePoint(new Point(label.Bounds.Width,0),w)!.Value.X;
            Assert.InRange(end,100,w.Bounds.Width); Assert.Equal(TextTrimming.CharacterEllipsis,label.TextTrimming);
        } finally { w.Close(); await theme.SetApplicationStyleAsync("Default",false); }
    }
    [AvaloniaTheory]
    [InlineData("Editing")][InlineData("Revision")][InlineData("Late")]
    public void CheckboxPointerAndKeyboardToggleWithoutOpeningCard(string kind)
    {
        var (vm, view) = List(kind);
        var card = new TrelloCard { Id = "qa", Name = "Synthetic card" };
        vm.Cards.Add(card);
        var w = new Window { Content = view, Width = 500, Height = 320 };
        try
        {
            w.Show(); Flush(w);
            var row = view.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "CardContainer");
            var checkbox = row.GetVisualDescendants().OfType<CheckBox>().Single();
            var point = checkbox.TranslatePoint(new Point(checkbox.Bounds.Width / 2, checkbox.Bounds.Height / 2), w)!.Value;
            w.MouseDown(point, MouseButton.Left); w.MouseUp(point, MouseButton.Left); Flush(w);
            Assert.True(checkbox.IsChecked);
            Assert.True(card.IsSelected);
            Assert.False(vm.IsDetailPanelOpen);
            Assert.Null(vm.SelectedCard);
            Assert.True(checkbox.Focus()); Tap(w, PhysicalKey.Space); Flush(w);
            Assert.False(checkbox.IsChecked);
            Assert.False(card.IsSelected);
            Assert.False(vm.IsDetailPanelOpen);
            Assert.Null(vm.SelectedCard);
            point = row.TranslatePoint(new Point(85, row.Bounds.Height / 2), w)!.Value;
            w.MouseDown(point, MouseButton.Left); w.MouseUp(point, MouseButton.Left); Flush(w);
            Assert.True(vm.IsDetailPanelOpen);
            Assert.Same(card, vm.SelectedCard);
        }
        finally { w.Close(); }
    }

    [AvaloniaTheory]
    [InlineData("Editing",true)][InlineData("Revision",true)][InlineData("Late",true)]
    [InlineData("Editing",false)][InlineData("Revision",false)][InlineData("Late",false)]
    public void ReorderRestoresCardFocus(string kind,bool cancel)
    {
        var (vm,view)=List(kind); var first=new TrelloCard {Id="qa1",Name="First",Pos=1000};
        vm.Cards.Add(first); vm.Cards.Add(new TrelloCard {Id="qa2",Name="Second",Pos=2000});
        var w=new Window {Content=view,Width=310,Height=220};
        try { w.Show(); Flush(w);
            Border Card(int index)=>view.GetVisualDescendants().OfType<Border>().Single(b=>b.Name=="CardContainer" && b.DataContext==vm.Cards[index]);
            var button=Card(0).FindAncestorOfType<Button>()!; Assert.True(button.Focus());
            var start=Card(0).TranslatePoint(new Point(70,24),w)!.Value;
            var end=Card(1).TranslatePoint(new Point(70,Card(1).Bounds.Height-4),w)!.Value;
            w.MouseDown(start,MouseButton.Left); w.MouseMove(start+new Vector(0,10),RawInputModifiers.LeftMouseButton);
            Assert.True(view.FindControl<Border>("Part_DragGhost")!.IsVisible);
            w.MouseMove(end,RawInputModifiers.LeftMouseButton); Assert.Same(first,vm.Cards[1]);
            if (!cancel && kind=="Editing") Save(w,"editing-reorder-preview");
            if(cancel) Tap(w,PhysicalKey.Escape); w.MouseUp(end,MouseButton.Left); Flush(w);
            var index=cancel?0:1; Assert.Same(first,vm.Cards[index]); Assert.Equal(cancel?1000:12000,first.Pos);
            Assert.False(view.FindControl<Border>("Part_DragGhost")!.IsVisible); Assert.False(view.FindControl<Border>("Part_DropLine")!.IsVisible);
            Assert.True(Card(index).FindAncestorOfType<Button>()!.IsFocused,$"Keyboard focus must return to the dragged card, found {w.FocusManager?.GetFocusedElement()}");
        } finally {w.Close();}
    }
    [AvaloniaFact]
    public void ComposerKeepsTypedDraftThroughResizeThenDispatchesEnterOnce()
    {
        var vm=new EditingCardListViewModel(new FakeDatabase()) {SelectedCard=new TrelloCard {Id="qa",Name=new string('W',400)}};
        var w=new CommentWindow {DataContext=vm,Width=240,Height=220};
        try { w.Show(); Flush(w); var toggle=w.FindControl<Button>("ComposerToggle")!;
            var box=w.FindControl<TextBox>("Part_CommentTextBox")!; Assert.True(toggle.Focus()); Tap(w,PhysicalKey.Space); Flush(w); Assert.True(box.IsFocused);
            var draft=string.Concat(Enumerable.Repeat("QA gyp Å ",40)); w.KeyTextInput(draft);
            w.Height=540; Flush(w); w.Height=220; Flush(w); Assert.True(box.IsFocused); Assert.Equal(draft,vm.NewCommentText);
            Save(w,"compact-composer"); int clicks=0; w.FindControl<Button>("Part_LaunchComment")!.Click+=(_,_)=>clicks++;
            Tap(w,PhysicalKey.Enter); Assert.Equal(1,clicks); Assert.Equal("",vm.NewCommentText);
        } finally {w.Close();}
    }
    [AvaloniaFact]
    public void SettingsDoneIsReachableAtItsMinimumAndReturnsFocus()
    {
        var anchor=new Button {Content="Settings"}; var owner=new Window {Content=anchor,Width=500,Height=400};
        var dialog=new ExplorerSettingsWindow();
        try { owner.Show(); Flush(owner); anchor.Focus(); var result=dialog.ShowDialog(owner);
            dialog.Width=dialog.MinWidth; dialog.Height=dialog.MinHeight; Flush(dialog);
            var done=dialog.GetVisualDescendants().OfType<Button>().Single(b=>Equals(b.Content,"Done"));
            var point=done.TranslatePoint(new Point(done.Bounds.Width/2,done.Bounds.Height/2),dialog)!.Value;
            Assert.InRange(point.X,0,dialog.Bounds.Width); Assert.InRange(point.Y,0,dialog.Bounds.Height);
            dialog.MouseDown(point,MouseButton.Left); dialog.MouseUp(point,MouseButton.Left); Flush(owner);
            Assert.True(result.IsCompletedSuccessfully); Assert.True(anchor.IsFocused);
        } finally {dialog.Close(); owner.Close();}
    }
    [AvaloniaFact]
    public void ExplorerSortSubmenuAcceptsOneKeyboardClick()
    {
        // Use the compiled production menu, without running an Explorer filesystem session.
        var view=new OutputExplorerView();
        var menu=Assert.IsType<ContextMenu>(view.Resources["BackgroundMenu"]);
        var anchor=new Button {Content="Synthetic file area", ContextMenu=menu};
        var w=new Window {Content=anchor,Width=280,Height=190};
        try { w.Show(); Flush(w); anchor.Focus();
            var point=anchor.TranslatePoint(new Point(36,24),w)!.Value;
            w.MouseDown(point,MouseButton.Right); w.MouseUp(point,MouseButton.Right); Flush(w);
            Assert.True(menu.IsOpen); var sort=(MenuItem)menu.Items[0]!;
            sort.Focus(); Tap(TopLevel.GetTopLevel(sort)!,PhysicalKey.ArrowRight); Flush(w); Assert.True(sort.IsSubMenuOpen);
            var date=(MenuItem)sort.Items[1]!; int clicks=0; date.Click+=(_,_)=>clicks++;
            Tap(TopLevel.GetTopLevel(date)!,PhysicalKey.ArrowDown); Assert.True(date.IsFocused);
            TopLevel.GetTopLevel(date)!.KeyPressQwerty(PhysicalKey.Enter,RawInputModifiers.None);
            w.KeyReleaseQwerty(PhysicalKey.Enter,RawInputModifiers.None); Flush(w);
            Assert.Equal(1,clicks); Assert.False(menu.IsOpen); Assert.False(sort.IsSubMenuOpen); Assert.True(anchor.IsFocused);
        } finally {menu.Close(); w.Close();}
    }
    [AvaloniaFact]
    public void EscapeDismissesIconPackPopupBeforeItsOwnerDialog()
    {
        var anchor=new Button {Content="Pick icon"}; var owner=new Window {Content=anchor,Width=500,Height=340}; var dialog=new IconPickerWindow();
        try { owner.Show(); Flush(owner); anchor.Focus(); var result=dialog.ShowDialog<string?>(owner); Flush(dialog);
            var pack=dialog.FindControl<ComboBox>("IconPack")!; Assert.True(pack.Focus()); Tap(dialog,PhysicalKey.F4); Flush(dialog);
            Assert.True(pack.IsDropDownOpen); Save(dialog,"icon-pack-dialog"); Tap(dialog,PhysicalKey.Escape); Flush(dialog); Assert.False(pack.IsDropDownOpen); Assert.False(result.IsCompleted); Assert.True(pack.IsFocused);
            dialog.KeyPressQwerty(PhysicalKey.Escape,RawInputModifiers.None);
            owner.KeyReleaseQwerty(PhysicalKey.Escape,RawInputModifiers.None); Flush(owner); Assert.True(result.IsCompletedSuccessfully); Assert.True(anchor.IsFocused);
        } finally {dialog.Close(); owner.Close();}
    }
}
