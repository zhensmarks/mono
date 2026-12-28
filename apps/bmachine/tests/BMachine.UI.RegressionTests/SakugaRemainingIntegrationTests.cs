using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;
using Avalonia.LogicalTree;
using BMachine.UI.Controls;
using BMachine.UI.Views;
using CommunityToolkit.Mvvm.Input;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class SakugaRemainingIntegrationTests
{
    [AvaloniaFact]
    public void ShunLoadsItsOriginalSegmentedArtworkInsteadOfShu()
    {
        var word = typeof(SakugaFxHost).GetMethod("Word", BindingFlags.NonPublic | BindingFlags.Static)!;
        var shun = (Geometry)word.Invoke(null, new object[] { "shun" })!;
        var shu = (Geometry)word.Invoke(null, new object[] { "shu" })!;
        Assert.NotEqual(shu.Bounds, shun.Bounds);
        using var stream = AssetLoader.Open(new Uri("avares://BMachine.UI/Assets/Sakuga/sfx/web/shun.svg"));
        var svg = XDocument.Load(stream);
        Assert.Equal("0 0 520 223", (string?)svg.Root!.Attribute("viewBox"));
        var path = (string)Assert.Single(svg.Descendants(), x => x.Name.LocalName == "path").Attribute("d")!;
        // Immutable upstream segmented/segmented.js WORDS.shun, commit 7528b254.
        Assert.Equal("04b30a3b63af123a3e43c699563443745fef2333273cc0a79b0b07817d3a19a4", Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path))).ToLowerInvariant());
        var expected = Geometry.Parse(path);
        Assert.Equal(expected.Bounds, shun.Bounds);
        for (int y = 0; y < 223; y += 7)
            for (int x = 0; x < 520; x += 7)
                Assert.Equal(expected.FillContains(new Point(x, y)), shun.FillContains(new Point(x, y)));
    }

    [AvaloniaTheory]
    [InlineData(false, true, "Full", false, "doon")]
    [InlineData(false, false, "Full", false, "doon")]
    [InlineData(true, true, "Full", false, "doon")]
    [InlineData(true, false, "Full", false, "doon")]
    [InlineData(true, true, "Off", false, null)]
    [InlineData(false, true, "Full", true, null)]
    public async Task BothProductionComposersRouteEnterAndClickThroughActualBeamLaunch(bool sidePanel, bool keyboard, string motion, bool reduced, string? expectedWord)
    {
        var theme = await TestLicensedSakuga.CreateThemeAsync();
        await theme.SetApplicationStyleAsync("Sakuga", false);
        Application.Current!.Resources["SakugaMotion"] = motion;
        Application.Current.Resources["SakugaReducedMotion"] = reduced;
        // No credentials in FakeDatabase: load/send return before constructing HTTP clients.
        var vm = new BMachine.UI.ViewModels.EditingCardListViewModel(new FakeDatabase())
        {
            SelectedCard = new BMachine.UI.Models.TrelloCard { Id = "isolated-card" },
            NewCommentText = "draft", IsCommentPanelOpen = true, IsDetailPanelOpen = false
        };
        Control view = sidePanel ? new CardDetailPanelHost { DataContext = vm } : new CommentWindow { DataContext = vm };
        var w = view as Window ?? new Window { Content = view };
        w.Width = 600; w.Height = 620;
        try
        {
            w.Show(); SettingsSidebarResizeTests.Flush(w);
            var editor = view.FindControl<TextBox>("Part_CommentTextBox")!;
            var send = view.FindControl<TrelloLaunchButton>("Part_LaunchComment")!;
            Assert.Same(vm.SendCommentCommand, send.Command);
            Assert.False(SakugaInteraction.GetEnabled(send));
            int clicks = 0; send.Click += (_, _) => clicks++;
            if (keyboard)
            {
                Assert.True(editor.Focus());
                w.KeyPress(Key.Enter, RawInputModifiers.None);
                w.KeyRelease(Key.Enter, RawInputModifiers.None);
            }
            else
            {
                var p = send.TranslatePoint(new Point(12, 12), w)!.Value;
                w.MouseDown(p, MouseButton.Left); w.MouseUp(p, MouseButton.Left);
            }
            Assert.Equal(1, clicks);
            Assert.Equal("", vm.NewCommentText); // real SendCommentCommand path, NOT backend success
            Assert.Empty(vm.Comments);
            Assert.Equal(expectedWord, AdornerLayer.GetAdornerLayer(send)?.Children.OfType<SakugaFxHost>().SingleOrDefault()?.LastWord);
        }
        finally
        {
            w.Close(); Application.Current.Resources["SakugaReducedMotion"] = false;
            await theme.SetApplicationStyleAsync("Default", false);
        }
    }

    [AvaloniaTheory]
    [InlineData("Full", false, "kasha")]
    [InlineData("Off", false, null)]
    [InlineData("Full", true, null)]
    public async Task NativeClipboardMenuActivationKeepsCommandAndUsesKasha(string motion, bool reduced, string? expectedWord)
    {
        var theme = await TestLicensedSakuga.CreateThemeAsync();
        await theme.SetApplicationStyleAsync("Sakuga", false);
        Application.Current!.Resources["SakugaMotion"] = motion;
        Application.Current.Resources["SakugaReducedMotion"] = reduced;
        int calls = 0; var parameter = new object(); object? received = null;
        var item = new MenuItem { Header = "Copy path", Classes = { "sakugaNativeCopy" }, CommandParameter = parameter,
            Command = new RelayCommand<object?>(p => { calls++; received = p; }) };
        var w = new Window { Width = 300, Height = 100, Content = new Menu { Items = { item } } };
        try
        {
            w.Show(); SettingsSidebarResizeTests.Flush(w);
            Assert.True(SakugaPopupInteraction.GetEnabled(item));
            Assert.True(item.Focus());
            w.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            w.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Assert.Equal(1, calls); Assert.Same(parameter, received);
            Assert.Equal(expectedWord, AdornerLayer.GetAdornerLayer(item)?.Children.OfType<SakugaFxHost>().SingleOrDefault()?.LastWord);
        }
        finally
        {
            w.Close(); Application.Current.Resources["SakugaReducedMotion"] = false;
            await theme.SetApplicationStyleAsync("Default", false);
        }
    }

    [Theory]
    [InlineData("DashboardView", 7)]
    [InlineData("OutputExplorerView", 4)]
    [InlineData("SpreadsheetView", 1)]
    public void ProductionClipboardBindingsOptIntoNativeCopyWithoutChangingGestures(string view, int expected)
    {
        var source = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(SourceFile())!, "../../src/BMachine.UI/Views", view + ".axaml"));
        var doc = XDocument.Load(source);
        var commandNames = new[] { "CopyPathCommand", "CopyOutputPathCommand", "CopyItemCommand", "CopyIdCommand" };
        var copies = doc.Descendants().Where(e => e.Name.LocalName is "Button" or "MenuItem" && commandNames.Any(n => ((string?)e.Attribute("Command"))?.Contains(n) == true)).ToArray();
        Assert.Equal(expected, copies.Length);
        Assert.All(copies, e => Assert.Contains("sakugaNativeCopy", ((string?)e.Attribute("Classes") ?? "").Split(' ')));
        if (view == "OutputExplorerView") Assert.All(copies, e => Assert.Equal("Ctrl+C", (string?)e.Attribute("InputGesture")));
    }
    private static string SourceFile([System.Runtime.CompilerServices.CallerFilePath] string path = "") => path;

    [AvaloniaFact]
    public async Task ContextMenuClipboardBeatSurvivesNativePopupCloseOnItsOwner()
    {
        var theme = await TestLicensedSakuga.CreateThemeAsync();
        await theme.SetApplicationStyleAsync("Sakuga", false);
        Application.Current!.Resources["SakugaMotion"] = "Full";
        Application.Current.Resources["SakugaReducedMotion"] = false;
        int calls = 0;
        var item = new MenuItem { Header = "Copy path", Classes = { "sakugaNativeCopy" }, Command = new RelayCommand(() => calls++) };
        var menu = new ContextMenu { Items = { item } };
        var anchor = new Button { Content = "Files", ContextMenu = menu };
        var w = new Window { Width = 300, Height = 160, Content = anchor };
        try
        {
            w.Show(); SettingsSidebarResizeTests.Flush(w);
            menu.Open(anchor); SettingsSidebarResizeTests.Flush(w);
            foreach (var c in new Control[] { item, anchor })
                if (AdornerLayer.GetAdornerLayer(c) is { } layer)
                    foreach (var host in layer.Children.OfType<SakugaFxHost>().ToArray()) layer.Children.Remove(host);
            item.Focus();
            TopLevel.GetTopLevel(item)!.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Assert.Equal(1, calls); Assert.False(menu.IsOpen);
            Assert.True(AdornerLayer.GetAdornerLayer(anchor)?.Children.OfType<SakugaFxHost>().SingleOrDefault()?.LastWord == "kasha", $"menu parent={menu.Parent}, placement={menu.PlacementTarget}; logical={string.Join(",", item.GetLogicalAncestors().Select(x => x.GetType().Name))}; visualRoot={item.GetVisualRoot()}");
        }
        finally { menu.Close(); w.Close(); await theme.SetApplicationStyleAsync("Default", false); }
    }

    [AvaloniaTheory]
    [InlineData("DocPanelView", "Copy logo", 3)]
    [InlineData("CardDetailPanelHost", "Copy Trello card link", 1)]
    [InlineData("LogPanelSidebar", "Copy log", 1)]
    public async Task ProductionClipboardButtonsUseDedicatedAdapterWithoutExecutingClipboard(string viewName, string commandName, int expected)
    {
        var theme = await TestLicensedSakuga.CreateThemeAsync();
        await theme.SetApplicationStyleAsync("Sakuga", false);
        Application.Current!.Resources["SakugaMotion"] = "Full";
        Application.Current.Resources["SakugaReducedMotion"] = false;
        var view = (Control)Activator.CreateInstance(typeof(CommentWindow).Assembly.GetType("BMachine.UI.Views." + viewName)!)!;
        var w = new Window { Width = 300, Height = 100 };
        try
        {
            // Reuse compiled production buttons without initializing VM services or
            // rendering unrelated app-only fonts. Clipboard commands are inert spies.
            var buttons = view.GetLogicalDescendants().OfType<Button>().Where(b => Equals(ToolTip.GetTip(b), commandName)).ToArray();
            Assert.Equal(expected, buttons.Length);
            foreach (var b in buttons)
            {
                Assert.Contains("sakugaNativeCopy", b.Classes);
                Assert.IsAssignableFrom<Panel>(b.Parent).Children.Remove(b);
                int calls = 0; object? received = null;
                var parameter = new object();
                b.ClearValue(Button.CommandProperty);
                b.CommandParameter = parameter;
                b.Bind(Button.CommandProperty, new Avalonia.Data.Binding { Source = new RelayCommand<object?>(p => { calls++; received = p; }) });
                b.IsVisible = true;
                w.Content = b;
                w.Show(); SettingsSidebarResizeTests.Flush(w);
                Assert.True(SakugaNativeFeedback.GetEnabled(b));
                Assert.False(SakugaInteraction.GetEnabled(b));
                Assert.True(b.Focus(), $"{viewName}: visible={b.IsEffectivelyVisible}, enabled={b.IsEffectivelyEnabled}, command={b.Command?.GetType().Name}, bounds={b.Bounds}, focusable={b.Focusable}");
                w.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
                w.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None);
                Assert.Equal("kasha", AdornerLayer.GetAdornerLayer(b)?.Children.OfType<SakugaFxHost>().SingleOrDefault()?.LastWord);
                Assert.Equal(1, calls);
                Assert.Same(parameter, received);
                if (AdornerLayer.GetAdornerLayer(b) is { } layer)
                    foreach (var host in layer.Children.OfType<SakugaFxHost>().ToArray()) layer.Children.Remove(host);
                w.Content = null;
            }
        }
        finally { w.Close(); await theme.SetApplicationStyleAsync("Default", false); }
    }
}
