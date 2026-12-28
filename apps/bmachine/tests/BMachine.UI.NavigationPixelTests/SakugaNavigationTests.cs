using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BMachine.UI.RegressionTests;
using BMachine.UI.Controls;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.NavigationPixelTests;

public class SakugaNavigationTests
{
    static StyleInclude Include(string name) => new(new Uri("avares://BMachine.UI/")) { Source = new Uri($"avares://BMachine.UI/Styles/{name}.axaml") };
    static void Flush(Window w) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); Dispatcher.UIThread.RunJobs(); }
    static byte[] Raster(Control c) { using var b = new RenderTargetBitmap(new PixelSize((int)c.Bounds.Width, (int)c.Bounds.Height)); b.Render(c); using var s = new MemoryStream(); b.Save(s); return s.ToArray(); }
    static void Shot(Window w, string name)
    {
        var root = Environment.GetEnvironmentVariable("BMACHINE_NAV_EVIDENCE");
        if (string.IsNullOrEmpty(root)) return;
        Directory.CreateDirectory(root); File.WriteAllBytes(Path.Combine(root, name + ".png"), Raster(w));
    }
    static Color ColorOf(IBrush? b) => Assert.IsAssignableFrom<ISolidColorBrush>(b).Color;
    static RadioButton[] Tabs(Control c, string group) => c.GetLogicalDescendants().OfType<RadioButton>().Where(t => t.GroupName == group).ToArray();

    [AvaloniaTheory]
    [InlineData(false)] [InlineData(true)]
    public async Task CompiledDashboardAndTrelloNavigationStateKeyboardAndDensityMatrix(bool light)
    {
        var app = Application.Current!;
        // Match production Semi; leaving Fluent present can silently test the wrong parts.
        var fluent = app.Styles.OfType<Avalonia.Themes.Fluent.FluentTheme>().Single();
        var semi = new Semi.Avalonia.SemiTheme(); app.Styles.Remove(fluent); app.Styles.Insert(0, semi);
        var nav = Include("TrelloNavigation"); var controls = Include("SakugaControls");
        app.Styles.Add(nav); app.Styles.Add(controls);
        var theme = await TestLicensedSakuga.CreateThemeAsync();
        await theme.SetApplicationStyleAsync("Sakuga", false);
        theme.SetTheme(light ? BMachine.SDK.ThemeVariantType.Light : BMachine.SDK.ThemeVariantType.Dark);
        var oldFont = app.Resources["FontPrimary"]; app.Resources["FontPrimary"] = new FontFamily("avares://BMachine.UI/Assets/Fonts#Inter");
        app.Resources["SakugaReducedMotion"] = true;
        var vm = (DashboardViewModel)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(DashboardViewModel));
        vm.LogItems = new(); vm.BatchVM = new BatchViewModel(null, null); vm.IsBatchVisible = true; vm.IsFolderLockerVisible = true;
        var dashboard = new DashboardView { DataContext = vm, Height = 600 };
        var board = new UnifiedTrelloView { Height = 250 };
        var panel = new StackPanel { Children = { dashboard, board } };
        var w = new Window { Width = 900, Height = 900, Content = panel };
        try
        {
            w.Show(); Flush(w);
            foreach (var c in w.GetVisualDescendants().OfType<Control>()) c.Transitions = new Avalonia.Animation.Transitions();
            var home = Tabs(dashboard, "NavTabs"); var trello = Tabs(board, "TrelloBoardTabs");
            Assert.Equal(3, home.Length); Assert.Equal(3, trello.Length);
            // Board fixture has no services/VM; expose only the compiled navigation band.
            var boardCalls = trello.ToDictionary(tab => tab, _ => 0);
            foreach (var t in trello)
            {
                t.IsVisible = true;
                t.Bind(Button.CommandProperty, new Avalonia.Data.Binding { Source = new CommunityToolkit.Mvvm.Input.RelayCommand(() => boardCalls[t]++) });
                foreach (var a in t.GetVisualAncestors().OfType<Control>()) a.IsVisible = true;
            }
            foreach (var b in board.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("bulkToolbar"))) b.IsVisible = false;
            board.FindControl<Grid>("Part_RightColumnContainer")!.IsVisible = false;
            foreach (var width in new[] { 640, 900, 1200 })
            {
                w.Width = width; Flush(w);
                foreach (var density in new[] { width < 760 ? "NavXs" : width < 1000 ? "NavSm" : "" })
                {
                    // Dashboard owns its density on the compiled Root; do not fight MeasureOverride.
                    board.Classes.Remove("NavSm"); board.Classes.Remove("NavXs");
                    if (density != "") board.Classes.Add(density);
                    Flush(w);
                    foreach (var group in new[] { home, trello })
                    {
                        foreach (var tab in group) tab.IsChecked = false;
                        foreach (var tab in group)
                        {
                            tab.IsChecked = false; w.MouseMove(new Point(0, 899)); Flush(w);
                            bool isBoardTab = boardCalls.TryGetValue(tab, out int clicks);
                            Assert.False(SakugaInteraction.GetEnabled(tab));
                            Assert.False(SakugaWebInteraction.GetEnabled(tab));
                            var face = tab.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PART_Root");
                            var pill = tab.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PART_Inner");
                            var resting = face.Bounds;
                            Assert.Equal(new Thickness(0), face.BorderThickness);
                            Assert.Equal(0, ColorOf(face.Background).A);
                            Assert.Equal(TabRailPixels.Resource("SakugaPaperBrush"), ColorOf(pill.Background));
                            Assert.Equal(TabRailPixels.Resource("SakugaInkBrush"), ColorOf(pill.BorderBrush));
                            var center = tab.TranslatePoint(new Point(tab.Bounds.Width / 2, tab.Bounds.Height / 2), w)!.Value;
                            w.MouseMove(center); Flush(w); Assert.True(tab.IsPointerOver, $"{tab.GroupName}/{string.Join(',', tab.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text))}: {center}, bounds {tab.Bounds}, visible {tab.IsEffectivelyVisible}, enabled {tab.IsEffectivelyEnabled}");
                            Assert.Equal(TabRailPixels.Resource("AccentSubtleHoverBrush"), ColorOf(pill.Background));
                            Assert.Equal(TabRailPixels.Resource("SakugaInkBrush"), ColorOf(pill.BorderBrush));
                            w.MouseDown(center, MouseButton.Left); Flush(w); Assert.True(tab.IsPressed);
                            w.MouseUp(center, MouseButton.Left); Flush(w); Assert.True(tab.IsChecked);
                            if (isBoardTab) Assert.Equal(clicks + 1, boardCalls[tab]);
                            Assert.False(SakugaTravel.GetSelected(tab));
                            // Active manga panel keeps the native short accent page marker.
                            var selectedFace = ColorOf(pill.Background);
                            Assert.NotEqual(TabRailPixels.Resource("SakugaPaperBrush"), selectedFace);
                            Assert.True(selectedFace.A > 0);
                            Assert.Equal(TabRailPixels.Resource("SakugaInkBrush"), ColorOf(pill.BorderBrush));
                            Assert.Equal(1, tab.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PART_Indicator").Opacity);
                            Assert.Equal(resting, face.Bounds);
                            // Real native keyboard activation, not a raised Click or replaced template.
                            tab.IsChecked = false; group.First(t => t != tab).Focus(NavigationMethod.Tab); Assert.True(tab.Focus(NavigationMethod.Tab)); Flush(w);
                            Assert.Equal(new Thickness(0), face.BorderThickness);
                            Assert.Null(tab.FocusAdorner);
                            Assert.Equal(TabRailPixels.Resource("AccentSubtleHoverBrush"), ColorOf(pill.Background));
                            Assert.Equal(TabRailPixels.Resource("AccentColorBrush"), ColorOf(pill.BorderBrush));
                            // Focus-only tab is not selected, so keep its page marker hidden.
                            Assert.Equal(0, tab.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PART_Indicator").Opacity);
                            Shot(w, $"focus-{light}-{width}-{tab.GroupName}");
                            w.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None); w.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None); Flush(w); Assert.True(tab.IsChecked);
                            if (isBoardTab) Assert.Equal(clicks + 2, boardCalls[tab]);
                            if (isBoardTab) continue; // Trello template owns width/trimming; geometry is checked by rail tests.
                            foreach (var text in tab.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("navLabel") && t.Text is not null))
                            {
                                var bounds = new Rect(text.TranslatePoint(default, tab)!.Value, text.Bounds.Size);
                                Assert.True(new Rect(tab.Bounds.Size).Deflate(1).Inflate(.5).Contains(bounds), $"{text.Text} {width}/{density}: {bounds} vs {tab.Bounds}");
                                Assert.True(text.Bounds.Height >= text.TextLayout.Height - .1);
                                if (tab.Classes.Contains("CompactTab"))
                                    Assert.True(text.TextLayout.WidthIncludingTrailingWhitespace <= text.Bounds.Width + .5, $"{text.Text} {width}/{density} layout {text.TextLayout.WidthIncludingTrailingWhitespace} bounds {text.Bounds} font {text.FontSize}/{text.FontWeight}/{text.FontStyle}, tab {tab.Bounds}, padding {tab.Padding} must fit without trimming");
                                {
                                    var formatted = new FormattedText(text.Text!, System.Globalization.CultureInfo.InvariantCulture,
                                        FlowDirection.LeftToRight, new Typeface(text.FontFamily, text.FontStyle, text.FontWeight), text.FontSize, Brushes.Black);
                                    var ink = formatted.BuildGeometry(default).Bounds.TransformToAABB(text.TransformToVisual(tab)!.Value);
                                    Assert.True(new Rect(tab.Bounds.Size).Deflate(3).Contains(ink), $"{text.Text}: italic ink {ink} must clear the cap in {tab.Bounds}.");
                                    Assert.InRange(ink.Center.X - tab.Bounds.Width / 2, -2, 2);
                                    Assert.InRange(ink.Center.Y - tab.Bounds.Height / 2, -3, 2);
                                }
                            }
                        }
                    }
                    w.FocusManager!.ClearFocus(); w.MouseMove(new Point(0, 899)); Flush(w);
                    foreach (var group in new[] { home, trello })
                    {
                        var rail = group[0].GetVisualAncestors().OfType<Border>().Single(b => b.Classes.Contains("outlinedNavigation"));
                        foreach (int index in new[] { 0, 1, 2 })
                        {
                            group[index].IsChecked = true; Flush(w);
                            Assert.False(SakugaTabChrome.GetEnabled(rail));
                            TabRailPixels.Shot(w, $"rail-{group[0].GroupName}-{light}-{width}-{index}", rail);
                            TabRailPixels.CheckOutlined(w, rail, group[index], group);
                        }
                    }
                    Shot(w, $"navigation-{light}-{width}-{density}");
                }
            }
        }
        finally
        {
            w.Close(); app.Resources["FontPrimary"] = oldFont; app.Resources["SakugaReducedMotion"] = false;
            await theme.SetApplicationStyleAsync("Default", false); app.Styles.Remove(controls); app.Styles.Remove(nav); app.Styles.Remove(semi); app.Styles.Insert(0, fluent);
        }
    }

    [AvaloniaTheory]
    [InlineData("Default", false)] [InlineData("Default", true)] [InlineData("Ink", false)] [InlineData("Ink", true)]
    public async Task InactiveStylesArePixelIdenticalAndActionsRemainUntouched(string style, bool light)
    {
        var app = Application.Current!; var nav = Include("TrelloNavigation"); var controls = Include("SakugaControls"); app.Styles.Add(nav); app.Styles.Add(controls);
        var theme = await TestLicensedSakuga.CreateThemeAsync(); await theme.SetApplicationStyleAsync(style, false);
        theme.SetTheme(light ? BMachine.SDK.ThemeVariantType.Light : BMachine.SDK.ThemeVariantType.Dark);
        // Remove only the new registration, then compare with it restored.
        var root = (Avalonia.Styling.Styles)controls.Loaded!;
        var newStyle = Assert.IsType<Avalonia.Styling.Styles>(root.Last()); root.Remove(newStyle);
        var rail = new Border { Classes = { "navBand", "outlinedNavigation" }, Child = new StackPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal,
            Children = { new RadioButton { Classes = { "TrelloBoardTab", "CompactTab" }, Content = "HOME", IsChecked = true },
                         new RadioButton { Classes = { "TrelloBoardTab", "CompactTab" }, Content = "BATCH" } }
        } };
        var native = new TabControl { Items = { new TabItem { Header = "Native" }, new TabItem { Header = "Second" } } };
        var p = new StackPanel { Children = { rail, new Button { Classes = { "primary" }, Content = "SEND" },
            new ListBox { ItemsSource = new[] { "Settings" }, SelectedIndex = 0 }, native } };
        var w = new Window { Width = 400, Height = 250, Content = p };
        try
        {
            w.Show(); Flush(w); foreach (var c in w.GetVisualDescendants().OfType<Control>()) c.Transitions = new Avalonia.Animation.Transitions(); Flush(w);
            var before = Raster(w); var bounds = p.Children.Select(c => c.Bounds).ToArray(); root.Add(newStyle); Flush(w);
            Assert.Equal(bounds, p.Children.Select(c => c.Bounds).ToArray()); Assert.Equal(before, Raster(w));
            await theme.SetApplicationStyleAsync("Sakuga", false); Flush(w);
            root.Remove(newStyle); Flush(w); var actionBefore = Raster(p.Children[1]); var settingsBefore = Raster(p.Children[2]);
            root.Add(newStyle); Flush(w); Assert.Equal(actionBefore, Raster(p.Children[1])); Assert.Equal(settingsBefore, Raster(p.Children[2]));
        }
        finally { if (!root.Contains(newStyle)) root.Add(newStyle); w.Close(); await theme.SetApplicationStyleAsync("Default", false); app.Styles.Remove(controls); app.Styles.Remove(nav); }
    }
}
