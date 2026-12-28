using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BMachine.SDK;
using BMachine.UI.RegressionTests;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using BMachine.UI.Views.Dialogs;
using Xunit;

namespace BMachine.UI.AvatarPixelTests;

public class ProductionSmallViewportPixelTests : IDisposable
{
    private readonly string? _oldRoot=Environment.GetEnvironmentVariable("BMACHINE_APPDATA_ROOT");
    private readonly string _isolatedRoot=Path.Combine(Path.GetTempPath(),"small-viewport-"+Guid.NewGuid().ToString("N"));
    public ProductionSmallViewportPixelTests() { Directory.CreateDirectory(_isolatedRoot); Environment.SetEnvironmentVariable("BMACHINE_APPDATA_ROOT",_isolatedRoot); }
    public void Dispose() { Environment.SetEnvironmentVariable("BMACHINE_APPDATA_ROOT",_oldRoot); try {Directory.Delete(_isolatedRoot,true);} catch {} }
    public static IEnumerable<object[]> Sizes => from w in new[] {520,800}
        from h in new[] {240,340,600} from dark in new[] {false,true} select new object[]{w,h,dark};
    private static void Flush(Window w) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); Dispatcher.UIThread.RunJobs(); }
    private static string Evidence => Environment.GetEnvironmentVariable("BMACHINE_SMALL_VIEWPORT_EVIDENCE") ?? Path.Combine(AppContext.BaseDirectory,"small-viewport-evidence");
    private static void Save(Window w,string name)
    {
        Flush(w); Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Directory.CreateDirectory(Evidence);
        using var bitmap=new RenderTargetBitmap(new PixelSize((int)w.ClientSize.Width,(int)w.ClientSize.Height));
        bitmap.Render(w); bitmap.Save(Path.Combine(Evidence,name+".png"));
        Assert.True(new FileInfo(Path.Combine(Evidence,name+".png")).Length>1000);
    }
    private static void Inside(Control c,Control root)
    {
        var p=c.TranslatePoint(default,root)!.Value;
        Assert.True(p.X>=-1 && p.Y>=-1 && p.X+c.Bounds.Width<=root.Bounds.Width+1 && p.Y+c.Bounds.Height<=root.Bounds.Height+1,
            $"{c.Name ?? c.GetType().Name}: {p} {c.Bounds.Size} outside {root.Bounds.Size}");
    }
    private static void ReachEnd(ScrollViewer s,Window w)
    {
        Assert.True(s.Viewport.Width>0 && s.Viewport.Height>0,$"Empty scroll viewport {s.Name}: {s.Viewport}");
        if(s.Extent.Height>s.Viewport.Height+1) { s.ScrollToEnd(); Flush(w); Assert.True(s.Offset.Y>0); }
    }
    [AvaloniaTheory,MemberData(nameof(Sizes))]
    public async Task AllSettingsSectionsRenderAndScroll(int width,int height,bool dark)
    {
        var theme=await TestLicensedSakuga.CreateThemeAsync();
        theme.SetTheme(dark?ThemeVariantType.Dark:ThemeVariantType.Light);
        await theme.SetApplicationStyleAsync("Sakuga",false);
        var styles=new StyleInclude(new Uri("avares://BMachine.UI/")){Source=new Uri("avares://BMachine.UI/Styles/SakugaControls.axaml")};
        Application.Current!.Styles.Add(styles);
        var db=new FakeDatabase();
        var language=new BMachine.UI.Services.LanguageService(db); await language.InitializeAsync();
        var vm=new SettingsViewModel(db,()=>{},languageService:language,notificationService:new FakeNotificationService(),platformService:new FakePlatformService(),themeService:theme,allowExternalIntegrations:false);
        await vm.InitializationTask;
        typeof(SettingsViewModel).GetProperty("PathSettingsVM")!.SetValue(vm,new PathSettingsViewModel(db,new FakeNotificationService()));
        vm.ApplicationStyle="Sakuga"; await vm.ApplicationStyleChangeTask; vm.SelectedThemeIndex=dark?1:0;
        theme.SetTheme(dark?ThemeVariantType.Dark:ThemeVariantType.Light);
        await theme.SetApplicationStyleAsync("Sakuga",false);
        var view=new SettingsView {DataContext=vm};
        var w=new Window {Width=width,Height=height,Content=view};
        try {
            w.Show(); Flush(w);
            for(int section=0;section<8;section++) {
                vm.SelectedMenuIndex=section; vm.IsMobileContentOpen=true; Flush(w);
                var pane=view.FindControl<Grid>("Part_ContentWrapper")!; Inside(pane,w);
                var scrolls=pane.GetVisualDescendants().OfType<ScrollViewer>().Where(s=>s.IsEffectivelyVisible && s.Bounds.Height>0).ToArray();
                Assert.NotEmpty(scrolls);
                Assert.True((bool)Application.Current.Resources["SakugaEnabled"]!);
                Save(w,$"settings-{section}-{width}x{height}-{(dark?"dark":"light")}-top");
                foreach(var text in pane.GetVisualDescendants().OfType<TextBlock>().Where(t=>t.IsEffectivelyVisible && t.Bounds.Width>0 && !string.IsNullOrEmpty(t.Text))) {
                    var x=text.TranslatePoint(default,pane)!.Value.X;
                    Assert.True(x>=-1 && x+text.Bounds.Width<=pane.Bounds.Width+1,$"section {section} horizontal text overflow: {text.Text} {text.Bounds} x={x} pane={pane.Bounds}");
                }
                ReachEnd(scrolls[0],w);
                Save(w,$"settings-{section}-{width}x{height}-{(dark?"dark":"light")}-end");
                foreach(var t in pane.GetVisualDescendants().OfType<TextBlock>().Where(t=>t.IsEffectivelyVisible && t.TextTrimming==TextTrimming.CharacterEllipsis && !string.IsNullOrWhiteSpace(t.Text)))
                    Assert.NotNull(ToolTip.GetTip(t));
            }
        } finally {w.Close(); Application.Current.Styles.Remove(styles); await theme.SetApplicationStyleAsync("Default",false);}
    }
    [AvaloniaTheory,MemberData(nameof(Sizes))]
    public async Task DashboardProfileAndBatchPreserveReachableActions(int width,int height,bool dark)
    {
        var theme=await TestLicensedSakuga.CreateThemeAsync(); theme.SetTheme(dark?ThemeVariantType.Dark:ThemeVariantType.Light); await theme.SetApplicationStyleAsync("Sakuga",false);
        var styles=new StyleInclude(new Uri("avares://BMachine.UI/")){Source=new Uri("avares://BMachine.UI/Styles/SakugaControls.axaml")};
        Application.Current!.Styles.Add(styles);
        var vm=(DashboardViewModel)RuntimeHelpers.GetUninitializedObject(typeof(DashboardViewModel));
        vm.LogItems=new(); vm.BatchVM=new BatchViewModel(null,null); vm.IsBatchVisible=true; vm.SelectedTabIndex=1;
        vm.AppVersion="15.25.6"; vm.UpdateCheckStatus="A long update status remains fully accessible through the footer tooltip"; vm.UserName="Verification profile"; vm.Greeting="A long greeting remains available in full from its tooltip"; vm.IsOnline=true; vm.HasPendingUpdate=true; vm.PendingUpdateVersion="99.99.99";
        var view=new DashboardView{DataContext=vm}; var w=new Window{Width=width,Height=height,Content=view};
        w.Styles.Add(new StyleInclude(new Uri("avares://BMachine.UI/")){Source=new Uri("avares://BMachine.UI/Styles/TrelloNavigation.axaml")});
        try {w.Show();Flush(w); Inside(view.FindControl<Border>("BatchFooter")!,w); Save(w,$"batch-{width}x{height}-{dark}");
            view.FindControl<Button>("Part_ProfileNavButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Flush(w); Assert.True(view.IsProfileDropdownOpen);
            var scroll=view.FindControl<ScrollViewer>("ProfileFlyoutBodyScroll")!; ReachEnd(scroll,w);
            Inside(view.FindControl<Button>("ProfileFlyoutLogoutButton")!,scroll); Inside(view.FindControl<Button>("ProfileFlyoutCheckUpdateButton")!,scroll);
            Save(w,$"profile-{width}x{height}-{dark}");
        } finally {w.Close();Application.Current!.Styles.Remove(styles);await theme.SetApplicationStyleAsync("Default",false);}
    }
    [AvaloniaTheory,MemberData(nameof(Sizes))]
    public async Task ToolboxAndUpdateKeepActionsInsideShortWindows(int width,int height,bool dark)
    {
        var theme=await TestLicensedSakuga.CreateThemeAsync(); theme.SetTheme(dark?ThemeVariantType.Dark:ThemeVariantType.Light); await theme.SetApplicationStyleAsync("Sakuga",false);
        var styles=new StyleInclude(new Uri("avares://BMachine.UI/")){Source=new Uri("avares://BMachine.UI/Styles/SakugaControls.axaml")};
        Application.Current!.Styles.Add(styles);
        var toolbox=new ToolboxWindow{Width=width,Height=height};
        toolbox.Styles.Add(new StyleInclude(new Uri("avares://BMachine.UI/")){Source=new Uri("avares://BMachine.UI/Styles/TrelloNavigation.axaml")});
        var update=new UpdateDialogWindow{Width=width,Height=height,SizeToContent=SizeToContent.Manual,DataContext=new {CurrentVersion="1.0",LatestVersion="2.0",IsApplyingUpdate=true,UpdateActionStatus=string.Join(" ",Enumerable.Repeat("Preparing updated components",20)),UpdateNoteItems=new[]{new BMachine.UI.Models.UpdateNoteItem{Rest=string.Join(" ",Enumerable.Repeat("Long release notes remain scrollable",60))}}}};
        try {toolbox.Show();Flush(toolbox); var launcher=toolbox.FindControl<ScrollViewer>("LauncherScroll")!; ReachEnd(launcher,toolbox); Save(toolbox,$"toolbox-{width}x{height}-{dark}");
            var modules=(ToolboxViewModel)toolbox.DataContext!;
            foreach(var module in modules.Modules.Where(m=>m.IsEnabled)) {
                modules.OpenModule(module); Flush(toolbox);
                Save(toolbox,$"module-{module.TargetTab}-{width}x{height}-{dark}-top");
                var scrolls=toolbox.GetVisualDescendants().OfType<ScrollViewer>().Where(s=>s.IsEffectivelyVisible && s.Bounds.Width>0 && s.Bounds.Height>0).ToArray();
                foreach(var s in scrolls) ReachEnd(s,toolbox);
                Save(toolbox,$"module-{module.TargetTab}-{width}x{height}-{dark}-end");
                foreach(var button in toolbox.GetVisualDescendants().OfType<Button>().Where(b=>b.IsEffectivelyVisible && b.Classes.Contains("Action"))) {
                    var ancestor=button.GetVisualAncestors().OfType<ScrollViewer>().FirstOrDefault();
                    if(ancestor is not null) {button.BringIntoView(); Flush(toolbox); Inside(button,ancestor);} else Inside(button,toolbox);
                }
                if(module.TargetTab==ToolboxTab.MantraNama) {
                    modules.MantraNamaVM.IsAdvancedMode=true; Flush(toolbox);
                    var form=toolbox.FindControl<ScrollViewer>("NamaFormScroll")!; ReachEnd(form,toolbox);
                    Save(toolbox,$"advanced-rename-{width}x{height}-{dark}");
                    foreach(var action in toolbox.GetVisualDescendants().OfType<Button>().Where(b=>b.IsEffectivelyVisible && b.Classes.Contains("Action"))) {action.BringIntoView();Flush(toolbox);Inside(action,form);}
                    modules.MantraNamaVM.IsAdvancedMode=false;
                }
                if(module.TargetTab==ToolboxTab.PsdBucin) {
                    modules.PsdBucinVM.IsManualModeActive=true;
                    foreach(var typing in new[]{false,true}) {
                        modules.PsdBucinVM.IsTypingMode=typing; Flush(toolbox);
                        Save(toolbox,$"manual-viewer-{typing}-{width}x{height}-{dark}");
                        foreach(var action in toolbox.GetVisualDescendants().OfType<Button>().Where(b=>b.IsEffectivelyVisible && (b.Classes.Contains("Warn") || b.Classes.Contains("Muted")))) Inside(action,toolbox);
                    }
                    modules.PsdBucinVM.IsManualModeActive=false;
                }
                modules.CloseOverlayCommand.Execute(null); Flush(toolbox);
            }
            update.Show();Flush(update); Save(update,$"update-{width}x{height}-{dark}");
            foreach(var action in update.GetVisualDescendants().OfType<Button>().Where(b=>b.Classes.Contains("updateAction"))) Inside(action,update);
            foreach(var s in update.GetVisualDescendants().OfType<ScrollViewer>().Where(s=>s.IsEffectivelyVisible)) ReachEnd(s,update);
        } finally {toolbox.Close();update.Close();Application.Current!.Styles.Remove(styles);await theme.SetApplicationStyleAsync("Default",false);}
    }
}
