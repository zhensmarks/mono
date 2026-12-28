using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BMachine.UI.Controls;
using BMachine.UI.Services;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using BMachine.UI.RegressionTests;
using Xunit;

namespace BMachine.UI.AutocompletePixelTests;

public class CommandAutocompleteTests
{
    static void Flush(Window w) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); Dispatcher.UIThread.RunJobs(); }
    static void Tap(Window w, PhysicalKey key) { w.KeyPressQwerty(key,RawInputModifiers.None); w.KeyReleaseQwerty(key,RawInputModifiers.None); Flush(w); }
    static string Evidence => Environment.GetEnvironmentVariable("BMACHINE_AUTOCOMPLETE_EVIDENCE") ?? throw new InvalidOperationException("Scratch evidence required");
    static T Part<T>(Control c,string name) where T:Control => c.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
    static void Save(Visual v, string name) { Directory.CreateDirectory(Evidence); using var bmp=new RenderTargetBitmap(new PixelSize((int)Math.Ceiling(v.Bounds.Width),(int)Math.Ceiling(v.Bounds.Height))); bmp.Render(v); bmp.Save(Path.Combine(Evidence,name+".png")); }
    static Color ColorOf(IBrush? brush)=>Assert.IsAssignableFrom<ISolidColorBrush>(brush).Color;
    static async Task Run(string style,bool light,bool reduced,Func<ThemeService,FakeDatabase,Task> action)
    {
        var previous=Environment.GetEnvironmentVariable("BMACHINE_APPDATA_ROOT");
        Environment.SetEnvironmentVariable("BMACHINE_APPDATA_ROOT", Path.Combine(Evidence,"data",Guid.NewGuid().ToString("N")));
        var app=Application.Current!;
        var semi=new StyleInclude(new Uri("avares://BMachine.UI/")) {Source=new Uri("avares://Semi.Avalonia/Themes/Index.axaml")};
        var fluent=app.Styles.OfType<Avalonia.Themes.Fluent.FluentTheme>().Single(); app.Styles.Remove(fluent); app.Styles.Insert(0,semi);
        var faces=new StyleInclude(new Uri("avares://BMachine.UI/")) {Source=new Uri("avares://BMachine.UI/Styles/SakugaControls.axaml")}; app.Styles.Add(faces);
        app.Resources["FontPrimary"]=new FontFamily("avares://BMachine.UI/Assets/Fonts#Inter");
        var db=new FakeDatabase(); var theme=await TestLicensedSakuga.CreateThemeAsync(db); await theme.SetApplicationStyleAsync(style,false);
        theme.SetTheme(light?BMachine.SDK.ThemeVariantType.Light:BMachine.SDK.ThemeVariantType.Dark);
        app.Resources["SakugaReducedMotion"]=reduced;
        try { await action(theme,db); }
        finally { await theme.SetApplicationStyleAsync("Default",false); app.Styles.Remove(faces); app.Styles.Remove(semi); app.Styles.Insert(0,fluent); Environment.SetEnvironmentVariable("BMACHINE_APPDATA_ROOT",previous); }
    }

    [AvaloniaTheory]
    [InlineData("Sakuga",false,false)][InlineData("Sakuga",true,false)]
    [InlineData("Sakuga",false,true)][InlineData("Sakuga",true,true)]
    [InlineData("Default",false,false)][InlineData("Default",true,false)]
    [InlineData("Ink",false,false)][InlineData("Ink",true,false)]
    public Task SyntheticTypingSelectionEscapeAndCompactContainment(string style,bool light,bool reduced) => Run(style,light,reduced,async (theme,db)=>
    {
        var box=new AutoCompleteBox {Width=220,Height=32,MinHeight=0,ItemsSource=new[]{"Alpha gyp Å","Alpine","Beta"},FilterMode=AutoCompleteFilterMode.Contains,MinimumPrefixLength=0};
        var w=new Window {Width=300,Height=240,Content=new StackPanel {Margin=new Thickness(16),Children={box}}};
        var prefix=$"{style}-{light}-{reduced}";
        try {
            w.Show(); Flush(w);
            var input=Part<TextBox>(box,"PART_TextBox");
            var nativeBorder=Part<Border>(input,"PART_ContentPresenterBorder"); // Semi, not Fluent fallback
            var popup=Part<Popup>(box,"PART_Popup");
            input.Focus(); w.KeyTextInput("Al"); Flush(w); Assert.True(box.IsDropDownOpen);
            var list=Assert.IsType<ListBox>(Assert.IsType<Border>(popup.Child).Child);
            Assert.Equal(2,list.ItemCount);
            File.WriteAllLines(Path.Combine(Evidence,"installed-semi-parts.txt"),box.GetVisualDescendants().Concat(popup.Child!.GetVisualDescendants()).Select(x=>$"{x.GetType().Name} #{x.Name} {x.Bounds}"));
            if(style=="Sakuga") {
                Assert.Equal(new CornerRadius(9),input.CornerRadius);
                await Task.Delay(200); Flush(w);
                Assert.Equal(ColorOf((IBrush)box.FindResource("SakugaPaperBrush")!),ColorOf(nativeBorder.Background));
                Assert.Equal(ColorOf((IBrush)box.FindResource("AccentColorBrush")!),ColorOf(nativeBorder.BorderBrush));
                Assert.IsType<SakugaAutocompleteSearch>(box.InnerLeftContent);
                Assert.Single(input.GetVisualDescendants().OfType<SakugaAutocompleteSearch>());
                Assert.Equal(new Thickness(2),Assert.IsType<Border>(popup.Child).BorderThickness);
            } else Assert.Null(box.InnerLeftContent);
            Tap(w,PhysicalKey.ArrowDown);
            Assert.Equal("Alpha gyp Å",list.SelectedItem);
            if(style=="Sakuga") {
                var row=list.GetVisualDescendants().OfType<ListBoxItem>().Single(x=>x.IsSelected);
                var face=Part<ContentPresenter>(row,"PART_ContentPresenter");
                Assert.Equal(ColorOf((IBrush)box.FindResource("SakugaInkBrush")!),ColorOf(face.Background));
                Assert.Equal(ColorOf((IBrush)box.FindResource("SakugaPaperBrush")!),ColorOf(row.GetVisualDescendants().OfType<TextBlock>().Single().Foreground));
            }
            Save(popup.Child!,prefix+"-selected-popup");
            Tap(w,PhysicalKey.Enter); Assert.Equal("Alpha gyp Å",box.SelectedItem); Assert.Equal("Alpha gyp Å",box.Text); Assert.False(box.IsDropDownOpen);
            input.SelectAll(); w.KeyTextInput("Be"); Flush(w); Assert.True(box.IsDropDownOpen); Assert.Equal(1,list.ItemCount);
            Tap(w,PhysicalKey.ArrowDown); Tap(w,PhysicalKey.Escape); Assert.False(box.IsDropDownOpen); Assert.Equal("Be",box.Text);
            foreach(var height in new[]{24,32,36}) foreach(var width in new[]{120,220}) {
                box.Height=height; box.Width=width; Flush(w);
                Assert.InRange(input.Bounds.Height,1,height);
                var text=Part<TextPresenter>(input,"PART_TextPresenter"); var p=text.TranslatePoint(default,box)!.Value;
                Assert.InRange(p.Y,1,height-1); Assert.InRange(p.Y+text.Bounds.Height,1,height-1);
                if(style=="Sakuga") { var mark=input.GetVisualDescendants().OfType<SakugaAutocompleteSearch>().Single(); var m=mark.TranslatePoint(default,box)!.Value; Assert.True(m.X+mark.Bounds.Width+4<=p.X); }
                await Task.Delay(180); Flush(w); Save(box,$"{prefix}-{height}x{width}");
            }
            DataValidationErrors.SetError(box,new InvalidOperationException("Synthetic validation")); Flush(w);
            Assert.True(DataValidationErrors.GetHasErrors(box)); Save(box,prefix+"-validation");
            DataValidationErrors.ClearErrors(box); box.IsEnabled=false; Flush(w); Assert.False(input.IsEffectivelyEnabled); Save(box,prefix+"-disabled");
            box.IsEnabled=true;
            if(style=="Sakuga") {
                await theme.SetApplicationStyleAsync("Default",false); Flush(w); Assert.Null(box.InnerLeftContent);
                await theme.SetApplicationStyleAsync("Sakuga",false); Flush(w); Assert.Single(input.GetVisualDescendants().OfType<SakugaAutocompleteSearch>());
                var supplied=new TextBlock {Text="Own"}; box.InnerLeftContent=supplied;
                await theme.SetApplicationStyleAsync("Default",false); await theme.SetApplicationStyleAsync("Sakuga",false); Flush(w); Assert.Same(supplied,box.InnerLeftContent);
            }
        } finally {w.Close();}
    });

    [AvaloniaTheory]
    [InlineData("Default",false)][InlineData("Default",true)]
    [InlineData("Ink",false)][InlineData("Ink",true)]
    [InlineData("Sakuga",false)][InlineData("Sakuga",true)]
    public Task CompiledSettingsEscapeDismissesSuggestionsBeforeSlotAndNavigation(string style,bool light) => Run(style,light,true,async (theme,db)=>
    {
        await db.SetAsync("Settings.Appearance.ApplicationStyle",style);
        var backCount=0;
        var vm=new SettingsViewModel(db,()=>backCount++,themeService:theme,allowExternalIntegrations:false);
        await vm.InitializationTask;
        vm.SelectedMenuIndex=2; vm.IsTrelloConnected=true;
        var alpha=new TrelloItem {Id="synthetic-alpha",Name="Alpha"};
        vm.MockBoards.Add(alpha); vm.MockBoards.Add(new TrelloItem {Id="synthetic-alpine",Name="Alpine"});
        var view=new SettingsView {DataContext=vm};
        var w=new Window {Width=900,Height=800,Content=view};
        try {
            w.Show(); vm.IsMobileContentOpen=true; Flush(w);
            var box=view.GetVisualDescendants().OfType<AutoCompleteBox>().First(x=>x.ValueMemberBinding!=null);
            box.BringIntoView(); Flush(w);
            var input=Part<TextBox>(box,"PART_TextBox");
            var slot=new RadialSlotViewModel {AbsoluteIndex=0};
            vm.SelectRadialSlotCommand.Execute(slot);
            Assert.True(slot.IsSelected); Assert.True(vm.IsSlotDetailsOpen);
            input.Focus(); w.KeyTextInput("Al"); Flush(w);
            Assert.True(box.IsDropDownOpen);
            Tap(w,PhysicalKey.ArrowDown);
            Tap(w,PhysicalKey.Escape);
            Assert.False(box.IsDropDownOpen); Assert.Equal("Al",box.Text);
            Assert.Null(box.SelectedItem); Assert.Null(vm.SelectedEditingBoard);
            Assert.True(vm.IsSlotDetailsOpen); Assert.Same(slot,vm.SelectedRadialSlot);
            Assert.False(vm.IsMobileView); Assert.Equal(0,backCount);
            // The next unhandled Escape closes slot details, not Settings.
            Tap(w,PhysicalKey.Escape);
            Assert.False(vm.IsSlotDetailsOpen); Assert.Null(vm.SelectedRadialSlot); Assert.False(slot.IsSelected);
            Assert.False(vm.IsMobileView); Assert.Equal(0,backCount);
            w.Width=500; Flush(w); vm.IsMobileContentOpen=true; Flush(w);
            box.BringIntoView(); Flush(w); input.Focus(); input.SelectAll(); w.KeyTextInput("Alp"); Flush(w);
            Assert.True(vm.IsMobileView); Assert.True(vm.IsMobileContentOpen); Assert.True(box.IsDropDownOpen);
            Tap(w,PhysicalKey.ArrowDown); Tap(w,PhysicalKey.Escape);
            Assert.False(box.IsDropDownOpen); Assert.Equal("Alp",box.Text);
            Assert.True(vm.IsMobileContentOpen); Assert.Equal(0,backCount);
            Tap(w,PhysicalKey.Escape);
            Assert.False(vm.IsMobileContentOpen); Assert.Equal(0,backCount);
            // With no child popup/details/mobile page, Escape navigates back.
            view.FindControl<TextBox>("SettingsSidebarSearchInput")!.Focus();
            Tap(w,PhysicalKey.Escape); Assert.Equal(1,backCount);
            // Escape remains a valid shortcut recording key (not navigation).
            vm.StartRecordingShortcutCommand.Execute(null); Assert.True(vm.IsRecordingShortcut);
            Tap(w,PhysicalKey.Escape); Assert.False(vm.IsRecordingShortcut); Assert.Equal(1,backCount);
            File.WriteAllText(Path.Combine(Evidence,$"settings-escape-accepted-{style}-{light}.txt"),
                "Native popup cancellation, query restoration, slot selection cleanup, mobile back, Settings back and shortcut recording passed. Production bindings unchanged by fixture.");
        } finally { w.Close(); }
    });

    [AvaloniaTheory]
    [InlineData(false)][InlineData(true)]
    public Task CompiledSettingsBoardAndListBindingsRemainNative(bool light) => Run("Sakuga",light,true,async (theme,db)=>
    {
        await db.SetAsync("Settings.Appearance.ApplicationStyle","Sakuga");
        var vm=new SettingsViewModel(db,()=>{},themeService:theme,allowExternalIntegrations:false);
        await vm.InitializationTask;
        Assert.True(string.IsNullOrEmpty(vm.TrelloApiKey)); Assert.True(string.IsNullOrEmpty(vm.TrelloToken));
        vm.SelectedMenuIndex=2; vm.IsTrelloConnected=true;
        var alpha=new TrelloItem {Id="synthetic-alpha",Name="Alpha"};
        var alpine=new TrelloItem {Id="synthetic-alpine",Name="Alpine"};
        vm.MockBoards.Add(alpha); vm.MockBoards.Add(alpine);
        foreach(var list in new[]{vm.EditingLists,vm.RevisionLists,vm.LateLists,vm.AccLists}) {list.Add(alpha);list.Add(alpine);}
        var view=new SettingsView {DataContext=vm}; var w=new Window {Width=900,Height=800,Content=view};
        try {
            w.Show(); vm.IsMobileContentOpen=true; await theme.SetApplicationStyleAsync("Sakuga",false); Flush(w);
            var boxes=view.GetVisualDescendants().OfType<AutoCompleteBox>().Where(x=>x.ValueMemberBinding!=null).ToArray(); Assert.Equal(9,boxes.Length);
            foreach(var box in boxes) {
                box.BringIntoView(); Flush(w); Assert.True(box.IsEffectivelyVisible);
                var input=Part<TextBox>(box,"PART_TextBox"); Assert.Equal(new CornerRadius(9),input.CornerRadius);
                Assert.Equal(AutoCompleteFilterMode.Contains,box.FilterMode); Assert.Equal(0,box.MinimumPrefixLength);
                input.Focus(); input.SelectAll(); w.KeyTextInput("Al"); Flush(w); Assert.True(box.IsDropDownOpen);
                Tap(w,PhysicalKey.ArrowDown); Tap(w,PhysicalKey.Enter); Assert.Same(alpha,box.SelectedItem); Assert.False(box.IsDropDownOpen);
                // Production Escape routing is exercised below and in the dedicated regression.
            }
            Assert.Same(alpha,vm.SelectedEditingBoard); Assert.Same(alpha,vm.SelectedEditingList);
            Assert.Same(alpha,vm.SelectedRevisionBoard); Assert.Same(alpha,vm.SelectedRevisionList);
            Assert.Same(alpha,vm.SelectedLateBoard); Assert.Same(alpha,vm.SelectedLateList);
            Assert.Same(alpha,vm.SelectedQcBoard); Assert.Same(alpha,vm.SelectedAccBoard); Assert.Same(alpha,vm.SelectedAccList);
            Save(w,$"settings-{light}");
            w.Width=500; vm.IsMobileContentOpen=true; Flush(w);
            foreach(var box in boxes) {
                box.BringIntoView(); Flush(w); var input=Part<TextBox>(box,"PART_TextBox");
                Assert.InRange(input.Bounds.Width,40,box.Bounds.Width);
                Assert.InRange(input.Bounds.Height,1,box.Bounds.Height);
                Assert.Single(input.GetVisualDescendants().OfType<SakugaAutocompleteSearch>());
            }
            Save(w,$"settings-narrow-{light}");
            // Exercise production routing unchanged: no diagnostic keybinding removal.
            var target=boxes[0]; var editor=Part<TextBox>(target,"PART_TextBox");
            foreach(var mode in new[]{"Default","Ink","Sakuga"}) {
                await theme.SetApplicationStyleAsync(mode,false); Flush(w);
                target.BringIntoView(); editor.Focus(); editor.SelectAll(); w.KeyTextInput("A"); Flush(w);
                editor.SelectAll(); w.KeyTextInput("Alp"); Flush(w);
                Assert.True(target.IsDropDownOpen);
                Tap(w,PhysicalKey.ArrowDown); Tap(w,PhysicalKey.Escape);
                Assert.False(target.IsDropDownOpen);
                Assert.Equal("Alp",target.Text);
                Assert.True(vm.IsMobileContentOpen);
            }
        } finally {w.Close();}
    });
}
