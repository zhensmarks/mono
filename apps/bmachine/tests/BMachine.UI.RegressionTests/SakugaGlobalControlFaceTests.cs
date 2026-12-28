using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.VisualTree;
using BMachine.UI.Controls;
using Xunit;

namespace BMachine.UI.RegressionTests;
public class SakugaGlobalControlFaceTests
{
    private BMachine.UI.Services.ThemeService _theme = null!;
    private async Task<Window> Open(Control control, bool reduced = false)
    {
        var app = Application.Current!;
        _theme = await TestLicensedSakuga.CreateThemeAsync();
        await _theme.SetApplicationStyleAsync("Sakuga",false);
        app.Resources["SakugaMotion"] = "Full";
        app.Resources["SakugaReducedMotion"] = reduced;
        var w = new Window { Width = 360, Height = 240, Content = control };
        w.Styles.Add(new StyleInclude(new Uri("avares://BMachine.UI/")) { Source = new Uri("avares://BMachine.UI/Styles/SakugaControls.axaml") });
        w.Show(); SettingsSidebarResizeTests.Flush(w); return w;
    }
    private async Task Close(Window w) { w.Close(); await _theme.SetApplicationStyleAsync("Default",false); Application.Current.Resources["SakugaReducedMotion"] = false; }
    private static void Press(Window w, Control c) { c.Focus(); w.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None); w.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None); }
    private static SakugaFxHost? Host(Control c) => AdornerLayer.GetAdornerLayer(c)?.Children.OfType<SakugaFxHost>().SingleOrDefault();
    [AvaloniaFact]
    public async Task ActualSwitchClassKeepsKeyboardAndPaintedEndpoints()
    {
        var toggle = new ToggleButton { Classes = { "Switch" }, Width = 44, Height = 24 }; var w = await Open(toggle, true);
        try { var face = Assert.Single(toggle.GetVisualDescendants().OfType<SakugaControlMark>(), x => x.Name == "PaintedSwitch"); Assert.Equal(0,face.Frame);
            Press(w, toggle); Assert.True(toggle.IsChecked); Assert.Equal(42,face.Frame); Assert.False(face.IsHitTestVisible); Assert.Null(Host(toggle));
            Press(w, toggle); Assert.False(toggle.IsChecked); }
        finally { await Close(w); }
    }
    [AvaloniaTheory]
    [InlineData("Action", "don")][InlineData("Muted", null)]
    public async Task DialogButtonsActivateOnce(string variant, string? word)
    {
        var b = new Button { Content = variant, Classes = {variant} }; int clicked = 0; b.Click += (_,_) => clicked++; var w = await Open(b);
        try { Press(w,b); Assert.Equal(1,clicked); Assert.Equal(word, Host(b)?.LastWord); Assert.Equal(variant == "Action", b.Classes.Contains("sakugaImpactFrame")); }
        finally { await Close(w); }
    }
    [AvaloniaFact]
    public async Task CheckboxCyclesNativeThreeStatesAndOnlyCheckIsLettered()
    {
        var check = new CheckBox { IsThreeState = true, Content = "Keep" }; var w = await Open(check);
        try { Assert.Contains(check.GetVisualDescendants().OfType<Control>(), x=>x.Name == "InkCheck");
            Press(w,check); Assert.True(check.IsChecked); Assert.Equal("zuza", Host(check)?.LastWord);
            AdornerLayer.GetAdornerLayer(check)!.Children.Remove(Host(check)!);
            Press(w,check); Assert.Null(check.IsChecked); Press(w,check); Assert.False(check.IsChecked); Assert.Null(Host(check)); }
        finally { await Close(w); }
    }
    private static async Task WaitForWord(Control target,string word, Window w)
    {
        for (int i=0;i<30 && Host(target)?.LastWord != word;i++) { await Task.Delay(20); /* Headless has no platform timer pump. Advance the production callback. */
            AdornerLayer.GetAdornerLayer(target)?.Children.OfType<SakugaControlBeat>().SingleOrDefault()?.Tick(); SettingsSidebarResizeTests.Flush(w); }
        Assert.Equal(word,Host(target)?.LastWord);
    }
    private static void ClearWord(Control c) { if (Host(c) is {} h) AdornerLayer.GetAdornerLayer(c)!.Children.Remove(h); }
    [AvaloniaFact]
    public async Task CapeHeaderKeyboardOpensThenClapsShut()
    {
        var exp = new Expander { Header="Details",Content="Expanded body" }; var w=await Open(exp);
        try { var header=exp.GetVisualDescendants().OfType<ToggleButton>().First(); Press(w,header);
            Assert.True(exp.IsExpanded); Assert.Equal("shu",Host(exp)?.LastWord); await WaitForWord(exp,"basa",w);
            ClearWord(exp); Press(w,header); Assert.False(exp.IsExpanded); Assert.Equal("pachin",Host(exp)?.LastWord); }
        finally { await Close(w); }
    }
    [AvaloniaFact]
    public async Task SelectSeamPageFlutterAndCloseUseNativeDropdown()
    {
        var combo=new ComboBox {ItemsSource=new[]{"First","Second"}, SelectedIndex=0}; var w=await Open(combo);
        try { combo.Focus(); w.KeyPressQwerty(PhysicalKey.F4,RawInputModifiers.None); Assert.True(combo.IsDropDownOpen);
            Assert.Equal("shupa",Host(combo)?.LastWord); await WaitForWord(combo,"patapata",w);
            ClearWord(combo); w.KeyPressQwerty(PhysicalKey.Escape,RawInputModifiers.None); Assert.False(combo.IsDropDownOpen);
            Assert.Equal("pachin",Host(combo)?.LastWord); Assert.Equal("First",combo.SelectedItem); }
        finally { await Close(w); }
    }
    [AvaloniaFact]
    public async Task AutocompleteTypingNavigatingAndAcceptingNeverExecutesAnAppCommand()
    {
        var ac=new AutoCompleteBox { ItemsSource=new[]{"alpha","alpine"}, MinimumPrefixLength=1 }; var w=await Open(ac);
        try { var input=ac.GetVisualDescendants().OfType<TextBox>().First(); input.Focus(); w.KeyTextInput("al");
            await WaitForWord(ac,"bashi",w); Assert.True(ac.IsDropDownOpen); ClearWord(ac);
            w.KeyPressQwerty(PhysicalKey.ArrowDown,RawInputModifiers.None); Assert.Equal("supa",Host(ac)?.LastWord); ClearWord(ac);
            w.KeyPressQwerty(PhysicalKey.Enter,RawInputModifiers.None); Assert.False(ac.IsDropDownOpen); Assert.Equal("alpha",ac.SelectedItem); Assert.Equal("don",Host(ac)?.LastWord); }
        finally { await Close(w); }
    }
    [AvaloniaFact]
    public async Task TooltipHasSilentDismissalBubbleTailAndUnchangedHoverDelay()
    {
        var button=new Button {Content="Help"}; var tip=new ToolTip {Content="Hint"}; ToolTip.SetTip(button,tip); var w=await Open(button);
        try { Assert.Equal(1400,ToolTip.GetShowDelay(button)); ToolTip.SetIsOpen(button,true); SettingsSidebarResizeTests.Flush(w);
            Assert.Equal("kachi",Host(button)?.LastWord); Assert.False(tip.IsHitTestVisible);
            Assert.Contains(tip.GetVisualDescendants().OfType<Control>(),c=>c.Name=="SpeechTail"); ClearWord(button);
            ToolTip.SetIsOpen(button,false); Assert.Null(Host(button)); }
        finally { await Close(w); }
    }
    [AvaloniaTheory][InlineData(true)][InlineData(false)]
    public async Task RealConfirmDialogReturnsOriginalResult(bool confirm)
    {
        var owner=await Open(new Border()); var dialog=new BMachine.UI.Views.Dialogs.MantraData.MantraConfirmDialog("Confirm","Continue?");
        dialog.Styles.Add(new StyleInclude(new Uri("avares://BMachine.UI/")) { Source = new Uri("avares://BMachine.UI/Styles/SakugaControls.axaml") });
        try { var result=dialog.ShowDialog<bool>(owner); SettingsSidebarResizeTests.Flush(dialog);
            var action=dialog.GetVisualDescendants().OfType<Button>().Single(x=>x.Classes.Contains(confirm?"Action":"Muted")); Press(dialog,action);
            Assert.True(result.IsCompleted); Assert.Equal(confirm,await result); }
        finally { dialog.Close(); await Close(owner); }
    }
    [AvaloniaTheory][InlineData(true)][InlineData(false)]
    public async Task TurningMotionOrThemeOffCancelsPendingCape(bool reduced)
    {
        var exp=new Expander { Header="Details", Content="Body" }; var w=await Open(exp);
        try { Press(w,exp.GetVisualDescendants().OfType<ToggleButton>().First()); Assert.True(exp.IsExpanded);
            var layer=AdornerLayer.GetAdornerLayer(exp)!; var pending=Assert.Single(layer.Children.OfType<SakugaControlBeat>());
            if (reduced) Application.Current!.Resources["SakugaReducedMotion"]=true; else await _theme.SetApplicationStyleAsync("Default",false);
            pending.Tick(); Assert.Empty(layer.Children.OfType<SakugaControlBeat>()); Assert.NotEqual("basa",Host(exp)?.LastWord);
        } finally { await Close(w); }
    }
    [AvaloniaFact]
    public async Task EscapeFromCommandSuggestionsDoesNotCommit()
    {
        var ac=new AutoCompleteBox { ItemsSource=new[]{"alpha","alpine"} }; var w=await Open(ac);
        try { ac.GetVisualDescendants().OfType<TextBox>().First().Focus(); w.KeyTextInput("al");
            await WaitForWord(ac,"bashi",w); w.KeyPressQwerty(PhysicalKey.ArrowDown,RawInputModifiers.None); ClearWord(ac);
            w.KeyPressQwerty(PhysicalKey.Escape,RawInputModifiers.None); Assert.False(ac.IsDropDownOpen); Assert.NotEqual("don",Host(ac)?.LastWord);
        } finally { await Close(w); }
    }
    [AvaloniaFact]
    public async Task TextEntryUsesFocusAndDustWithoutLettering()
    {
        var input = new TextBox(); var w = await Open(input);
        try { input.Focus(); w.KeyTextInput("ink"); Assert.True(input.IsFocused); Assert.Equal("ink",input.Text); Assert.Null(Host(input)); }
        finally { await Close(w); }
    }
}