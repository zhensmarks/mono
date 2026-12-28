using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Data;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BMachine.UI.RegressionTests;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.CompactPixelTests;

public class BatchToolbarGeometryTests
{
    static void Flush(Window w) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); Dispatcher.UIThread.RunJobs(); }
    static void Save(Window w, string name)
    {
        if (Environment.GetEnvironmentVariable("BMACHINE_BATCH_EVIDENCE") is not {} dir) return;
        Directory.CreateDirectory(dir);
        using var image = new RenderTargetBitmap(PixelSize.FromSize(w.ClientSize, 1));
        image.Render(w); image.Save(Path.Combine(dir, name + ".png"));
    }
    static void EqualSize(double expected, double actual) => Assert.InRange(actual, expected - .1, expected + .1);
    static void CheckIcon(Button b, double size, Window w)
    {
        EqualSize(size,b.Bounds.Height); EqualSize(size,b.Bounds.Width);
        var icon = Assert.Single(b.GetVisualDescendants().OfType<PathIcon>().Where(x => x.IsEffectivelyVisible));
        EqualSize(16,icon.Bounds.Width); EqualSize(16,icon.Bounds.Height);
        var center=icon.TranslatePoint(new Point(8,8),b)!.Value;
        Assert.InRange(center.X,size/2-.6,size/2+.6); Assert.InRange(center.Y,size/2-.6,size/2+.6);
        var face=b.GetVisualDescendants().OfType<ContentPresenter>().FirstOrDefault(x=>x.Name=="PART_ContentPresenter");
        Assert.NotNull(face); EqualSize(size,face!.Bounds.Height);
        Assert.True(face.BorderThickness.Top >= 1);
        var start=b.TranslatePoint(default,w)!.Value;
        Assert.InRange(start.X,0,w.ClientSize.Width-size); Assert.InRange(start.Y,0,w.ClientSize.Height-size);
    }

    [AvaloniaTheory]
    [InlineData("Default",false)][InlineData("Default",true)]
    [InlineData("Ink",false)][InlineData("Ink",true)]
    [InlineData("Sakuga",false)][InlineData("Sakuga",true)]
    public async Task CompiledBatchAndRegulerToolbarsShareDensityAndNativeFaces(string style,bool dark)
    {
        var previous=Environment.GetEnvironmentVariable("BMACHINE_APPDATA_ROOT");
        var root=Path.Combine(Environment.GetEnvironmentVariable("TMPDIR")!,"batch-toolbar-tests",Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root); Environment.SetEnvironmentVariable("BMACHINE_APPDATA_ROOT",root);
        var app=Application.Current!;
        // The shared Skia harness starts with a dark-only resource include. Match
        // production's selected theme rather than merely changing Semi's variant.
        var harnessDark=app.Resources.MergedDictionaries.OfType<ResourceInclude>().Single(x=>x.Source!.ToString().EndsWith("/Themes/DarkTheme.axaml"));
        var themeIndex=app.Resources.MergedDictionaries.IndexOf(harnessDark);
        app.Resources.MergedDictionaries.Remove(harnessDark);
        var palette=new ResourceInclude(new Uri("avares://BMachine.UI/")){Source=new Uri($"avares://BMachine.UI/Themes/{(dark?"Dark":"Light")}Theme.axaml")};
        app.Resources.MergedDictionaries.Insert(themeIndex,palette);
        var fluent=app.Styles.OfType<FluentTheme>().SingleOrDefault(); if(fluent!=null) app.Styles.Remove(fluent);
        var semi=new Semi.Avalonia.SemiTheme(); app.Styles.Insert(0,semi);
        var sakuga=new StyleInclude(new Uri("avares://BMachine.UI/")){Source=new Uri("avares://BMachine.UI/Styles/SakugaControls.axaml")}; app.Styles.Add(sakuga);
        var oldFont=app.Resources["FontPrimary"]; app.Resources["FontPrimary"]=new FontFamily("avares://BMachine.UI/Assets/Fonts#Inter");
        var theme=await TestLicensedSakuga.CreateThemeAsync();
        theme.SetTheme(dark?BMachine.SDK.ThemeVariantType.Dark:BMachine.SDK.ThemeVariantType.Light);
        await theme.SetApplicationStyleAsync(style,false);
        var dashboard=new DashboardView(); var footer=dashboard.FindControl<Border>("BatchFooter")!;
        ((Panel)footer.Parent!).Children.Remove(footer); Grid.SetRow(footer,0);
        var school=dashboard.FindControl<Grid>("BatchSchoolRow") ?? footer.GetVisualDescendants().OfType<Grid>().Single(x=>x.Name=="BatchSchoolRow");
        var picker=school.Children.OfType<ComboBox>().Single();
        var scripts=dashboard.FindControl<ItemsControl>("BatchScripts")!;
        scripts.ItemsSource=new[]{new Script(Geometry.Parse("M1,1 L15,1 L15,15 L1,15 Z"),"Synthetic script")};
        var regulerVm=new ForjaRegulerViewModel(new FakeDatabase()); await regulerVm.InitializationTask;
        var reguler=new ForjaRegulerView{DataContext=regulerVm,Width=260,HorizontalAlignment=HorizontalAlignment.Left}; var search=reguler.FindControl<TextBox>("SchoolSearch")!;
        var month=reguler.FindControl<ComboBox>("MonthFilter")!;
        var refresh=reguler.FindControl<Button>("SchoolRefresh")!;
        Assert.Same(regulerVm.RefreshCommand,refresh.Command);
        var host=new StackPanel{Spacing=12,Children={footer,reguler}};
        var w=new Window{Width=620,Height=280,Content=host};
        try
        {
            w.Show(); Flush(w);
            // Extracting the compiled footer removes ElementName=Root. Resolve that
            // one ancestor-dependent binding to an inert command for real pointer states.
            scripts.GetVisualDescendants().OfType<Button>().Single().Bind(Button.CommandProperty,
                new Binding("Command"){Source=new {Command=new InertCommand()}});
            Flush(w);
            foreach(var size in new[]{24d,32d,36d})
            {
                app.Resources["DensityBtnHeight"]=size; app.Resources["DensityIconBtn"]=size; Flush(w);
                var buttons=footer.GetVisualDescendants().OfType<Button>().Where(x=>x.IsEffectivelyVisible).ToArray();
                Assert.Equal(3,buttons.Length);
                foreach(var b in buttons) CheckIcon(b,size,w);
                EqualSize(size,picker.Bounds.Height); CheckIcon(refresh,size,w);
                EqualSize(size,search.Bounds.Height); EqualSize(size,month.Bounds.Height);
                Assert.True(month.Bounds.Width>=96,"Month label and chevron need their own readable width.");
                var label=month.GetVisualDescendants().OfType<TextBlock>().First(x=>x.Text=="Semua bulan" && x.IsEffectivelyVisible);
                Assert.True(label.Bounds.Height>=label.TextLayout.Height-.1,$"Month text clipped vertically: {label.Bounds} / {label.TextLayout.Height}");
                Assert.True(label.Bounds.Width>=label.TextLayout.Width-.1,"Month label clipped horizontally.");
                var labelStart=label.TranslatePoint(default,month)!.Value;
                Assert.InRange(labelStart.Y,1,size-label.Bounds.Height-1);
                var y=buttons[0].TranslatePoint(default,w)!.Value.Y;
                foreach(var b in buttons) EqualSize(y,b.TranslatePoint(default,w)!.Value.Y);
                foreach(var target in buttons)
                foreach(var state in new[]{"rest","hover","pressed"})
                {
                    var p=target.TranslatePoint(new Point(size/2,size/2),w)!.Value;
                    if(state=="hover") w.MouseMove(p);
                    if(state=="pressed") w.MouseDown(p,MouseButton.Left);
                    Flush(w); foreach(var b in buttons) CheckIcon(b,size,w);
                    if(state=="hover") Assert.True(target.IsPointerOver);
                    if(state=="pressed") Assert.True(target.IsPressed);
                    Save(w,$"batch-{style}-{(dark?"dark":"light")}-{size}-{target.Name ?? "Script"}-{state}");
                    if(state=="pressed") {w.MouseMove(new Point(610,270),RawInputModifiers.LeftMouseButton);w.MouseUp(new Point(610,270),MouseButton.Left);}
                }
            }
        }
        finally
        {
            w.Close(); await theme.SetApplicationStyleAsync("Default",false);
            app.Styles.Remove(sakuga); app.Styles.Remove(semi); if(fluent!=null)app.Styles.Insert(0,fluent);
            app.Resources["FontPrimary"]=oldFont; BMachine.UI.Services.UiDensityService.Apply(BMachine.UI.Services.UiDensity.Normal);
            app.Resources.MergedDictionaries.Remove(palette); app.Resources.MergedDictionaries.Insert(themeIndex,harnessDark);
            Environment.SetEnvironmentVariable("BMACHINE_APPDATA_ROOT",previous);
        }
    }
    [AvaloniaTheory]
    [InlineData("Default", false)][InlineData("Default", true)]
    [InlineData("Ink", false)][InlineData("Ink", true)]
    [InlineData("Sakuga", false)][InlineData("Sakuga", true)]
    public async Task RegulerSearchRowUsesCompactIconDensityWithoutClipping(string style, bool dark)
    {
        var previous = Environment.GetEnvironmentVariable("BMACHINE_APPDATA_ROOT");
        var root = Path.Combine(Environment.GetEnvironmentVariable("TMPDIR")!, "reguler-compact", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root); Environment.SetEnvironmentVariable("BMACHINE_APPDATA_ROOT", root);
        var app = Application.Current!;
        var fluent = app.Styles.OfType<FluentTheme>().SingleOrDefault();
        if (fluent != null) app.Styles.Remove(fluent);
        var semi = new Semi.Avalonia.SemiTheme(); app.Styles.Insert(0, semi);
        var sakuga = new StyleInclude(new Uri("avares://BMachine.UI/")) { Source = new Uri("avares://BMachine.UI/Styles/SakugaControls.axaml") }; app.Styles.Add(sakuga);
        var oldFont = app.Resources["FontPrimary"];
        app.Resources["FontPrimary"] = new FontFamily("avares://BMachine.UI/Assets/Fonts#Inter");
        var harnessDark = app.Resources.MergedDictionaries.OfType<ResourceInclude>().Single(x => x.Source!.ToString().EndsWith("/Themes/DarkTheme.axaml"));
        var index = app.Resources.MergedDictionaries.IndexOf(harnessDark);
        app.Resources.MergedDictionaries.Remove(harnessDark);
        var palette = new ResourceInclude(new Uri("avares://BMachine.UI/")) { Source = new Uri($"avares://BMachine.UI/Themes/{(dark ? "Dark" : "Light")}Theme.axaml") };
        app.Resources.MergedDictionaries.Insert(index, palette);
        var theme = await TestLicensedSakuga.CreateThemeAsync();
        theme.SetTheme(dark ? BMachine.SDK.ThemeVariantType.Dark : BMachine.SDK.ThemeVariantType.Light);
        await theme.SetApplicationStyleAsync(style, false);
        var vm = new ForjaRegulerViewModel(new FakeDatabase()); await vm.InitializationTask;
        var view = new ForjaRegulerView { DataContext = vm };
        var w = new Window { Width = 260, Height = 110, Content = view };
        try
        {
            w.Show(); Flush(w);
            var search = view.FindControl<TextBox>("SchoolSearch")!;
            var month = view.FindControl<ComboBox>("MonthFilter")!;
            var refresh = view.FindControl<Button>("SchoolRefresh")!;
            Assert.Same(vm.RefreshCommand, refresh.Command);
            foreach (var density in new[] { BMachine.UI.Services.UiDensity.Normal, BMachine.UI.Services.UiDensity.Compact, BMachine.UI.Services.UiDensity.Comfortable })
            foreach (var width in new[] { 260d, 180d })
            {
                BMachine.UI.Services.UiDensityService.Apply(density); w.Width = width; Flush(w);
                var expected = (double)app.Resources["DensityIconBtn"]!;
                // Settle native brush transitions before judging icon contrast.
                await Task.Delay(180); Flush(w);
                Save(w, $"reguler-{style}-{(dark ? "dark" : "light")}-{density}-{width}");
                EqualSize(expected, search.Bounds.Height); EqualSize(expected, month.Bounds.Height);
                CheckIcon(refresh, expected, w);
                var a = search.TranslatePoint(default, w)!.Value;
                var b = month.TranslatePoint(default, w)!.Value;
                var c = refresh.TranslatePoint(default, w)!.Value;
                EqualSize(a.Y, b.Y); EqualSize(a.Y, c.Y);
                Assert.Equal("Cari", search.Watermark);
                Assert.True(search.Bounds.Width >= 40);
                Assert.True(a.X + search.Bounds.Width + 3.9 <= b.X, $"{density}/{width}: search {a}/{search.Bounds}, month {b}/{month.Bounds}, refresh {c}/{refresh.Bounds}; parts: {string.Join("; ", month.GetVisualDescendants().OfType<Control>().Select(x => $"{x.GetType().Name}#{x.Name} {x.Bounds} m={x.Margin}"))}");
                Assert.True(b.X + month.Bounds.Width + 3.9 <= c.X);
                Assert.True(c.X + refresh.Bounds.Width <= width + .1);
                var label = month.GetVisualDescendants().OfType<TextBlock>().First(x => x.Text == "Semua bulan" && x.IsEffectivelyVisible);
                Assert.True(label.Bounds.Width >= label.TextLayout.Width - .1, "Full default month label must remain readable.");
                Assert.True(label.Bounds.Height >= label.TextLayout.Height - .1);
                var p = label.TranslatePoint(default, month)!.Value;
                Assert.InRange(p.Y, 1, expected - label.Bounds.Height - 1);
                if (style == "Sakuga")
                {
                    var searchFace = search.GetVisualDescendants().OfType<Border>().Single(x => x.Name == "PART_ContentPresenterBorder");
                    var monthFace = month.GetVisualDescendants().OfType<Border>().Single(x => x.Name == "Background");
                    var refreshFace = refresh.GetVisualDescendants().OfType<ContentPresenter>().Single(x => x.Name == "PART_ContentPresenter");
                    var glyph = month.GetVisualDescendants().OfType<PathIcon>().Single(x => x.Name == "DropDownGlyph");
                    var glyphLeft = glyph.TranslatePoint(default, month)!.Value.X;
                    Assert.Equal(new CornerRadius(8), searchFace.CornerRadius);
                    Assert.Equal(searchFace.CornerRadius, monthFace.CornerRadius);
                    Assert.Equal(searchFace.CornerRadius, refreshFace.CornerRadius);
                    Assert.True(p.X >= 7.5, $"Month label left inset: {p.X}");
                    Assert.True(glyphLeft - (p.X + label.TextLayout.Width) >= 3,
                        $"Month label {p.X}+{label.TextLayout.Width} crowds glyph {glyphLeft} (at {width}/{density}).");
                    Assert.True(month.Bounds.Width - glyphLeft - glyph.Bounds.Width >= 7.5, "Month chevron needs an outer gutter.");
                    Assert.True(search.Focus(NavigationMethod.Tab)); Flush(w);
                    var editor = search.GetVisualDescendants().OfType<TextPresenter>().Single(x => x.Name == "PART_TextPresenter");
                    Assert.True(editor.TranslatePoint(default, search)!.Value.X >= 7.5, "The focused search editor needs the same inset as its watermark.");
                    Assert.Equal(new CornerRadius(8), searchFace.CornerRadius);
                    Save(w, $"reguler-{style}-{dark}-{density}-{width}-focus");
                }
                Assert.True(month.Focus(NavigationMethod.Tab));
                w.KeyPressQwerty(PhysicalKey.F4, RawInputModifiers.None); w.KeyReleaseQwerty(PhysicalKey.F4, RawInputModifiers.None); Flush(w);
                Assert.True(month.IsDropDownOpen); Save(w, $"reguler-{style}-{dark}-{density}-{width}-open");
                w.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None); w.KeyReleaseQwerty(PhysicalKey.Escape, RawInputModifiers.None); Flush(w);
                Assert.False(month.IsDropDownOpen);
                Assert.Equal("Semua bulan", month.SelectedItem);
                w.FocusManager!.ClearFocus(); Flush(w);
            }
        }
        finally
        {
            w.Close(); await theme.SetApplicationStyleAsync("Default", false);
            app.Styles.Remove(sakuga); app.Styles.Remove(semi); if (fluent != null) app.Styles.Insert(0, fluent);
            app.Resources["FontPrimary"] = oldFont;
            BMachine.UI.Services.UiDensityService.Apply(BMachine.UI.Services.UiDensity.Normal);
            app.Resources.MergedDictionaries.Remove(palette); app.Resources.MergedDictionaries.Insert(index, harnessDark);
            Environment.SetEnvironmentVariable("BMACHINE_APPDATA_ROOT", previous);
        }
    }

    public record Script(Geometry IconGeometry,string ToolTipText);
    sealed class InertCommand : System.Windows.Input.ICommand
    {
        public event EventHandler? CanExecuteChanged { add {} remove {} }
        public bool CanExecute(object? parameter)=>true;
        public void Execute(object? parameter) { }
    }
}
