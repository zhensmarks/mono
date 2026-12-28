using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BMachine.UI.Controls;
using BMachine.UI.RegressionTests;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.CompactPixelTests;

public class KineticStepperTests
{
    static void Flush(Window w) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); Dispatcher.UIThread.RunJobs(); }
    static void PumpScheduler()
    {
        var scheduler=typeof(SakugaStepperPulse).Assembly.GetType("BMachine.UI.Controls.SakugaScheduler")!;
        var active=(IEnumerable<Action>)scheduler.GetField("Active",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic)!.GetValue(null)!;
        foreach(var tick in active.ToArray()) tick();
    }
    static void Tap(Window w, PhysicalKey key) { w.KeyPressQwerty(key, RawInputModifiers.None); w.KeyReleaseQwerty(key, RawInputModifiers.None); Flush(w); }
    static T Part<T>(Control c, string name) where T : Control => c.GetVisualDescendants().OfType<T>().Single(x => x.Name == name);
    static void Click(Window w, Control c)
    {
        var p = c.TranslatePoint(new Point(c.Bounds.Width/2,c.Bounds.Height/2),w)!.Value;
        w.MouseMove(p); w.MouseDown(p,MouseButton.Left); w.MouseUp(p,MouseButton.Left); Flush(w);
    }
    [AvaloniaTheory]
    [InlineData("Sakuga",false,false)][InlineData("Sakuga",true,false)]
    [InlineData("Sakuga",false,true)][InlineData("Sakuga",true,true)]
    [InlineData("Default",false,false)][InlineData("Ink",true,false)]
    public async Task ActualSettingsNativeSpinAndCompactRender(string style,bool light,bool reduced)
    {
        var previous = Environment.GetEnvironmentVariable("BMACHINE_APPDATA_ROOT");
        var root = Path.Combine(Environment.GetEnvironmentVariable("BMACHINE_SETTINGS_TEST_ROOT")!,Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root); Environment.SetEnvironmentVariable("BMACHINE_APPDATA_ROOT",root);
        var app = Application.Current!;
        var previousFont=app.Resources["FontPrimary"]; app.Resources["FontPrimary"]=new Avalonia.Media.FontFamily("avares://BMachine.UI/Assets/Fonts#Inter");
        var semi = new StyleInclude(new Uri("avares://BMachine.UI/")) { Source=new Uri("avares://Semi.Avalonia/Themes/Index.axaml") };
        var faces = new StyleInclude(new Uri("avares://BMachine.UI/")) { Source=new Uri("avares://BMachine.UI/Styles/SakugaControls.axaml") };
        var fluent=app.Styles.OfType<Avalonia.Themes.Fluent.FluentTheme>().Single(); app.Styles.Remove(fluent);
        app.Styles.Insert(0,semi); app.Styles.Add(faces);
        var theme = await TestLicensedSakuga.CreateThemeAsync();
        await theme.SetApplicationStyleAsync(style,false);
        theme.SetTheme(light ? BMachine.SDK.ThemeVariantType.Light : BMachine.SDK.ThemeVariantType.Dark);
        var vm = new SettingsViewModel { SelectedMenuIndex=2 };
        var view = new SettingsView { DataContext=vm };
        var w = new Window { Content=view,Width=900,Height=760 };
        var evidence=Environment.GetEnvironmentVariable("BMACHINE_SETTINGS_EVIDENCE")!; Directory.CreateDirectory(evidence);
        var prefix=$"stepper-{style}-{(light ? "light" : "dark")}-{reduced}";
        try
        {
            w.Show(); Flush(w); vm.IsMobileContentOpen=true;
            await theme.SetApplicationStyleAsync(style,false);
            app.Resources["SakugaMotion"]="Full"; app.Resources["SakugaReducedMotion"]=reduced; Flush(w);
            var numbers=view.GetVisualDescendants().OfType<NumericUpDown>().Where(n=>n.Maximum==3600).ToArray();
            Assert.Equal(4,numbers.Length);
            vm.EditingRefreshSeconds=60; vm.RevisionRefreshSeconds=120; vm.LateRefreshSeconds=300; vm.PointsRefreshSeconds=3600; Flush(w);
            foreach(var n in numbers)
            {
                Assert.Equal(5,n.Minimum); Assert.Equal(3600,n.Maximum); Assert.Equal(5,n.Increment); Assert.Equal("0",n.FormatString);
                Assert.False(n.ClipValueToMinMax); Assert.True(n.AllowSpin);
            }
            // Exercise all four controls while still in the compiled Settings tree.
            foreach(var n in numbers)
            {
                n.BringIntoView(); Flush(w);
                var editor=Part<TextBox>(n,"PART_TextBox"); editor.Focus(); editor.SelectAll(); w.KeyTextInput("125"); Tap(w,PhysicalKey.Enter);
                Assert.Equal(125,n.Value);
                int notifications=0; EventHandler<NumericUpDownValueChangedEventArgs> count=(_,_)=>notifications++;
                n.ValueChanged+=count;
                Tap(w,PhysicalKey.ArrowUp); Assert.Equal(130,n.Value); Assert.Equal(1,notifications);
                notifications=0; Click(w,Part<RepeatButton>(n,"PART_DecreaseButton")); Assert.Equal(125,n.Value); Assert.Equal(1,notifications);
                n.ValueChanged-=count;
            }
            Assert.Equal(125,vm.EditingRefreshSeconds); Assert.Equal(125,vm.RevisionRefreshSeconds); Assert.Equal(125,vm.LateRefreshSeconds); Assert.Equal(125,vm.PointsRefreshSeconds);
            vm.EditingRefreshSeconds=60; vm.RevisionRefreshSeconds=120; vm.LateRefreshSeconds=300; vm.PointsRefreshSeconds=3600; Flush(w);
            numbers[^1].BringIntoView(); Flush(w);
            await Task.Delay(500); PumpScheduler(); Flush(w);
            using(var bitmap=new RenderTargetBitmap(new PixelSize(900,760))) { bitmap.Render(w); bitmap.Save(Path.Combine(evidence,prefix+"-settings.png")); }
            // Keep the compiled Settings instances and their real bindings; compact sizing
            // is exercised in a dedicated host without invoking any application service.
            var panel=(Panel)numbers[0].Parent!; numbers[0].DataContext=vm; panel.Children.Remove(numbers[0]);
            var n0=numbers[0]; w.Content=new Border { Padding=new Thickness(12), Child=n0 }; n0.VerticalAlignment=Avalonia.Layout.VerticalAlignment.Top;
            n0.Width=128; n0.Height=36; Flush(w);
            var text=Part<TextBox>(n0,"PART_TextBox"); var spinner=Part<ButtonSpinner>(n0,"PART_Spinner");
            Assert.NotNull(Part<Border>(text,"PART_ContentPresenterBorder")); // actual Semi, not a Fluent fallback
            var plus=Part<RepeatButton>(spinner,"PART_IncreaseButton"); var minus=Part<RepeatButton>(spinner,"PART_DecreaseButton");
            int changes=0; n0.ValueChanged+=(_,_)=>changes++;
            var pulse=w.GetVisualDescendants().OfType<SakugaStepperPulse>().SingleOrDefault();
            text.Focus(); text.SelectAll(); w.KeyTextInput("125"); Tap(w,PhysicalKey.Enter);
            Assert.Equal(125,n0.Value); Assert.Equal(125,vm.EditingRefreshSeconds);
            Assert.Equal(0,pulse?.AcceptedSpins ?? 0);
            changes=0; Tap(w,PhysicalKey.ArrowUp); Assert.Equal(130,n0.Value); Assert.Equal(1,changes);
            changes=0; Tap(w,PhysicalKey.ArrowDown); Assert.Equal(125,n0.Value); Assert.Equal(1,changes);
            changes=0; Click(w,plus); Assert.Equal(130,n0.Value); Assert.Equal(1,changes);
            changes=0; Click(w,minus); Assert.Equal(125,n0.Value); Assert.Equal(1,changes);
            if(style=="Sakuga")
            {
                Assert.NotNull(pulse); Assert.Equal(4,pulse!.AcceptedSpins); Assert.Equal(-1,pulse.Direction); Assert.Equal(!reduced,pulse.IsScheduled);
                using(var bitmap=new RenderTargetBitmap(new PixelSize(900,100))) { bitmap.Render(w); bitmap.Save(Path.Combine(evidence,prefix+"-decrement-impact.png")); }
                await Task.Delay(300); PumpScheduler(); Flush(w); Assert.False(pulse.IsScheduled);
            }
            // Invalid text is rejected by the same native parser, without step feedback.
            text.Focus(); text.SelectAll(); w.KeyTextInput("9999"); Tap(w,PhysicalKey.Enter); Assert.Equal(125,n0.Value);
            text.SelectAll(); w.KeyTextInput("125"); Tap(w,PhysicalKey.Enter);
            n0.Height=double.NaN;
            var normalBorder=spinner.BorderBrush;
            DataValidationErrors.SetErrors(n0,new object[]{"Invalid interval (synthetic)"}); Flush(w);
            Assert.True(DataValidationErrors.GetHasErrors(n0));
            if(style=="Sakuga") Assert.NotEqual(normalBorder?.ToString(),spinner.BorderBrush?.ToString());
            using(var bitmap=new RenderTargetBitmap(new PixelSize(160,180))) { bitmap.Render(n0); bitmap.Save(Path.Combine(evidence,prefix+"-validation.png")); }
            DataValidationErrors.ClearErrors(n0); n0.Height=36; Flush(w);
            n0.SetCurrentValue(NumericUpDown.ValueProperty,3600m); Flush(w); changes=0;
            Click(w,plus); Tap(w,PhysicalKey.ArrowUp); Assert.Equal(0,changes); Assert.Equal(3600,n0.Value);
            n0.SetCurrentValue(NumericUpDown.ValueProperty,5m); Flush(w); changes=0;
            Click(w,minus); Tap(w,PhysicalKey.ArrowDown); Assert.Equal(0,changes); Assert.Equal(5,n0.Value);
            n0.SetCurrentValue(NumericUpDown.ValueProperty,3600m); Flush(w);
            if(style=="Sakuga") Assert.Equal(4,pulse!.AcceptedSpins);
            foreach(var height in new[]{24,32,36})
            foreach(var width in new[]{96,128,200})
            {
                n0.Width=width; n0.Height=height; n0.MinHeight=height; Flush(w);
                Assert.True(text.Bounds.Height<=height,$"height={height}; numeric={n0.Bounds}; "+string.Join("; ",n0.GetVisualDescendants().OfType<Control>().Select(c=>$"{c.GetType().Name}#{c.Name}={c.Bounds} min={c.MinHeight} margin={c.Margin}")));
                foreach(var part in new Control[]{text,plus,minus})
                {
                    var p=part.TranslatePoint(default,n0)!.Value;
                    Assert.True(p.X>=0 && p.Y>=0 && p.X+part.Bounds.Width<=n0.Bounds.Width+.1 && p.Y+part.Bounds.Height<=n0.Bounds.Height+.1,$"{part.Name} exceeds {n0.Bounds}: {p}/{part.Bounds}");
                }
                if(style=="Sakuga")
                {
                    Click(w,minus);
                    var digit=Part<Avalonia.Controls.Presenters.TextPresenter>(text,"PART_TextPresenter");
                    foreach(var corner in new[]{new Point(0,0),new Point(digit.Bounds.Width,digit.Bounds.Height)})
                    {
                        var p=digit.TranslatePoint(corner,text)!.Value;
                        Assert.True(p.X>=-.1 && p.Y>=-.1 && p.X<=text.Bounds.Width+.1 && p.Y<=text.Bounds.Height+.1,$"Moving digit outside {width}x{height}: {p}/{text.Bounds}");
                    }
                    app.Resources["SakugaMotion"]="Off"; PumpScheduler(); Assert.False(pulse!.IsScheduled);
                    app.Resources["SakugaMotion"]="Full";
                    n0.SetCurrentValue(NumericUpDown.ValueProperty,3600m); Flush(w);
                    var inner=Part<Border>(text,"PART_ContentPresenterBorder"); Assert.Equal(new Thickness(0),inner.BorderThickness);
                    var formatted=new Avalonia.Media.FormattedText("3600",System.Globalization.CultureInfo.InvariantCulture,Avalonia.Media.FlowDirection.LeftToRight,new Avalonia.Media.Typeface(text.FontFamily,text.FontStyle,text.FontWeight),text.FontSize,text.Foreground);
                    Assert.True(formatted.Width<=text.Bounds.Width-text.Padding.Left-text.Padding.Right,$"Full 3600 glyph width {formatted.Width} exceeds editor {text.Bounds}");
                    File.WriteAllText(Path.Combine(evidence,prefix+$"-{width}x{height}.txt"),$"Numeric={n0.Bounds}; TextBox={text.Bounds}; border={inner.BorderThickness}; background={inner.Background}; font={text.FontFamily}; error={DataValidationErrors.GetHasErrors(n0)}");
                }
                using var bitmap=new RenderTargetBitmap(new PixelSize(width+16,64)); bitmap.Render(n0); bitmap.Save(Path.Combine(evidence,prefix+$"-semi-{width}x{height}.png"));
            }
            n0.IsReadOnly=true; changes=0; Click(w,minus); Assert.Equal(0,changes); n0.IsReadOnly=false;
            n0.IsEnabled=false; changes=0; Click(w,minus); Assert.Equal(0,changes); n0.IsEnabled=true;
            // Native RepeatButton owns held spin, including its unchanged repeat timing.
            n0.SetCurrentValue(NumericUpDown.ValueProperty,100m); Flush(w);
            var held=plus.TranslatePoint(new Point(plus.Bounds.Width/2,plus.Bounds.Height/2),w)!.Value;
            w.MouseMove(held); w.MouseDown(held,MouseButton.Left); await Task.Delay(650); Flush(w); w.MouseUp(held,MouseButton.Left); Flush(w);
            Assert.True(n0.Value>=110,$"Native repeat did not advance: {n0.Value}");
            if(style=="Sakuga")
            {
                app.Resources["SakugaReducedMotion"]=true; PumpScheduler(); Assert.False(pulse!.IsScheduled);
                app.Resources["SakugaReducedMotion"]=false; Click(w,minus); Assert.True(pulse.IsScheduled);
                var host=w.Content; w.Content=null; Flush(w); Assert.False(pulse.IsScheduled); Assert.Null(pulse.GetVisualRoot());
                w.Content=host; Flush(w);
                Click(w,minus); pulse=w.GetVisualDescendants().OfType<SakugaStepperPulse>().Single(); Assert.True(pulse.IsScheduled);
            }
            await theme.SetApplicationStyleAsync("Default",false); Flush(w);
            Assert.Empty(w.GetVisualDescendants().OfType<SakugaStepperPulse>());
            Assert.DoesNotContain(n0.GetVisualDescendants().OfType<Border>(),b=>b.Name=="KineticFrame");
            Assert.False(pulse?.IsScheduled ?? false);
            vm.EditingRefreshSeconds=75; Flush(w); Assert.Equal(75,n0.Value);
            w.Content=null; Flush(w); Assert.False(pulse?.IsScheduled ?? false);
        }
        finally { w.Close(); await theme.SetApplicationStyleAsync("Default",false); app.Styles.Remove(faces);app.Styles.Remove(semi); app.Styles.Insert(0,fluent); app.Resources["FontPrimary"]=previousFont; app.Resources["SakugaReducedMotion"]=false;Environment.SetEnvironmentVariable("BMACHINE_APPDATA_ROOT",previous); }
    }
}
