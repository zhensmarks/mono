using System.Reflection;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BMachine.UI.Messages;
using BMachine.UI.Models;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using CommunityToolkit.Mvvm.Messaging;
using Xunit;

namespace BMachine.UI.RegressionTests;

[Collection(RadialTestAppData.CollectionName)]
public sealed class RadialLayoutEditorTests
{
    [AvaloniaTheory]
    [InlineData(1120)]
    [InlineData(350)]
    public async Task RealPointerDragSwapsInnerAndOuterSlotsAndReopensInLiveOrder(int width)
    {
        using var fixture = new Fixture();
        var vm = await fixture.OpenSettings();
        var view = new SettingsView { DataContext = vm };
        var fallback = new Style(s => s.OfType<TextBlock>().Class("navLabel"))
        {
            Setters = { new Setter(TextBlock.FontFamilyProperty, FontFamily.Default) }
        };
        view.Styles.Add(fallback);
        var window = new Window { Content = view, Width = width, Height = 850 };
        try
        {
            window.Show();
            Pump(window);
            if (vm.IsMobileView)
                Click(window, Center(view.FindControl<ListBoxItem>("SettingsItemScriptManager")!, window));
            var parent = Inner(view, Fixture.GroupKey);
            var peer = Inner(view, Fixture.Standalone);
            var firstPoint = Center(parent, window);
            var secondPoint = Center(peer, window);
            Drag(window, firstPoint, secondPoint);
            Assert.Equal(secondPoint, Center(Inner(view, Fixture.GroupKey), window));
            Assert.Equal(firstPoint, Center(Inner(view, Fixture.Standalone), window));
            var packedBefore = vm.RadialSlots.Where(x => x.Script != null).Select(x => x.Script!.OriginalName).ToArray();
            var empty = view.FindControl<ItemsControl>("RadialSlotsControl")!.GetVisualDescendants().OfType<Button>()
                .First(x => x.IsEffectivelyVisible && x.DataContext is RadialSlotViewModel { IsEmpty: true });
            Drag(window, firstPoint, Center(empty, window));
            var packedAfter = vm.RadialSlots.Where(x => x.Script != null).Select(x => x.Script!.OriginalName).ToArray();
            Assert.Equal(Fixture.Standalone, packedAfter[^1]);
            Assert.Equal(packedBefore.Where(x => x != Fixture.Standalone), packedAfter[..^1]);

            Click(window, Center(Inner(view, Fixture.GroupKey), window));
            var artboard = view.FindControl<Grid>("RadialEditorArtboard")!;
            var wheel = view.FindControl<Border>("RadialWheelCard")!;
            var outer = OuterButtons(view);
            if (width == 350)
            {
                var origin = artboard.TranslatePoint(default, window)!.Value;
                var edge = artboard.TranslatePoint(new Point(320, 0), window)!.Value;
                Assert.InRange(edge.X - origin.X, 200, 319.5);
            }
            Assert.Equal(3, outer.Length);
            Assert.All(outer, x =>
            {
                var left = x.TranslatePoint(default, wheel)!.Value;
                var right = x.TranslatePoint(new Point(x.Bounds.Width, x.Bounds.Height), wheel)!.Value;
                Assert.True(left.X >= 0 && left.Y >= 0 && right.X <= wheel.Bounds.Width && right.Y <= wheel.Bounds.Height);
            });
            var initial = vm.RadialOuterSlots.Select(x => x.Id).ToArray();
            var mainBeforeOuterDrag = File.ReadAllText(fixture.Metadata);
            var from = Center(outer[0], window);
            var to = Center(outer[2], window);
            Click(window, from);
            Assert.Equal(initial, vm.RadialOuterSlots.Select(x => x.Id));
            window.MouseDown(from, MouseButton.Left);
            window.MouseMove(to, RawModifiersLeft);
            Pump(window);
            Assert.Equal(new[] { initial[2], initial[1], initial[0] }, vm.RadialOuterSlots.Select(x => x.Id));
            Assert.Equal(mainBeforeOuterDrag, File.ReadAllText(fixture.Metadata));
            window.KeyPress(Key.Escape, RawInputModifiers.None);
            window.MouseUp(to, MouseButton.Left);
            Pump(window);
            Assert.Equal(initial, vm.RadialOuterSlots.Select(x => x.Id));
            Assert.Equal(mainBeforeOuterDrag, File.ReadAllText(fixture.Metadata));
            window.MouseDown(from, MouseButton.Left);
            window.MouseMove(to, RawModifiersLeft);
            window.MouseUp(Center(artboard, window), MouseButton.Left);
            Pump(window);
            Assert.Equal(initial, vm.RadialOuterSlots.Select(x => x.Id));
            Assert.Equal(mainBeforeOuterDrag, File.ReadAllText(fixture.Metadata));
            Drag(window, from, to);

            var reopened = await fixture.OpenSettings();
            reopened.SelectRadialSubmenu(Fixture.GroupKey);
            var live = new RadialMenuViewModel(null);
            Assert.Equal(reopened.RadialSlots.Where(x => x.Script != null).Select(x => (x.Script!.Name, x.Angle)),
                live.VisibleItems.Where(x => !x.IsNavigation).Select(x => (x.FullName, x.Angle)));
            Enter(live, live.VisibleItems.Single(x => x.FullName == "Fixture Group"));
            Assert.Equal(new[] { initial[2], initial[1], initial[0] }, live.SubmenuItems.Select(x => Path.GetFileName(x.ScriptPath)));
            Assert.Equal(reopened.RadialOuterSlots.Select(x => x.Angle), live.SubmenuItems.Select(x => x.Angle));
            foreach (var (preview, actual) in reopened.RadialOuterSlots.Zip(live.SubmenuItems))
            {
                Assert.Equal(actual.X + 30, preview.X + preview.Size / 2, 5);
                Assert.Equal(actual.Y + 14, preview.Y + preview.Size / 2, 5);
            }
            reopened.LoadScriptOrder();
            Assert.DoesNotContain(reopened.ActionScriptOrderList, x => x.Key.StartsWith("__radial_submenu__:"));
            Assert.Equal(fixture.GroupsBefore, File.ReadAllText(fixture.Groups));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task DynamicChoicesKeepTheirRouteIdsAndOnlyCurrentChoicesAreShown()
    {
        // Production views exercised earlier in this testhost can leave live weak-messenger
        // recipients until GC. This fixture owns the synthetic document response; isolate it
        // from those unrelated views rather than making duplicate replies order-dependent.
        WeakReferenceMessenger.Default.Reset();
        using var fixture = new Fixture();
        fixture.EnableScript("SEND-TEXT.jsx", 2);
        fixture.EnableScript("psdbucin_v3.pyw", 3);
        var tabs = new[] { new DocTabSnapshot("id-1", 1, "First"), new DocTabSnapshot("id-2", 2, "Second"), new DocTabSnapshot("id-3", 3, "Third") };
        var recipient = new object();
        WeakReferenceMessenger.Default.Register<GetDocTabsRequestMessage>(recipient, (_, msg) => msg.Reply(tabs));
        try
        {
            var vm = await fixture.OpenSettings();
            foreach (var key in new[] { "SEND-TEXT.jsx", "psdbucin_v3.pyw" })
            {
                vm.SelectRadialSubmenu(key);
                var before = vm.RadialOuterSlots.Select(x => x.Id).ToArray();
                Assert.True(before.Length >= 2);
                Assert.True(vm.BeginRadialOuterPreview(before[0]));
                vm.PreviewRadialOuterSwap(1);
                vm.CommitRadialOuterPreview();
                var live = new RadialMenuViewModel(null);
                Enter(live, live.VisibleItems.Single(x => Path.GetFileName(x.ScriptPath) == key));
                var expected = before.ToArray();
                (expected[0], expected[1]) = (expected[1], expected[0]);
                var routeIds = live.SubmenuItems.Select(x => key.EndsWith(".jsx") ? x.TabId : x.ToolboxTarget!.Value.ToString());
                Assert.Equal(expected, routeIds);
                Assert.Equal(vm.RadialOuterSlots.Select(x => x.Angle), live.SubmenuItems.Select(x => x.Angle));
            }
            tabs = new[] { tabs[0], tabs[2] };
            var reopened = await fixture.OpenSettings();
            reopened.SelectRadialSubmenu("SEND-TEXT.jsx");
            Assert.Equal(new[] { "id-1", "id-3" }, reopened.RadialOuterSlots.Select(x => x.Id));
        }
        finally { WeakReferenceMessenger.Default.UnregisterAll(recipient); }
    }

    private static Button Inner(SettingsView view, string id) => view.FindControl<ItemsControl>("RadialSlotsControl")!
        .GetVisualDescendants().OfType<Button>().Single(x => x.IsEffectivelyVisible && x.Tag is RadialSlotViewModel s && s.Script?.OriginalName == id);
    private static Button[] OuterButtons(SettingsView view) => view.FindControl<ItemsControl>("RadialOuterSlotsControl")!
        .GetVisualDescendants().OfType<Button>().Where(x => x.IsEffectivelyVisible).ToArray();
    private static Point Center(Control element, Window window) => element.TranslatePoint(new Point(element.Bounds.Width / 2, element.Bounds.Height / 2), window)!.Value;
    private static void Pump(Window window) { Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); Dispatcher.UIThread.RunJobs(); }
    private const RawInputModifiers RawModifiersLeft = RawInputModifiers.LeftMouseButton;
    private static void Click(Window window, Point at) { window.MouseDown(at, MouseButton.Left); window.MouseUp(at, MouseButton.Left); Pump(window); }
    private static void Drag(Window window, Point from, Point to)
    { window.MouseDown(from, MouseButton.Left); window.MouseMove(to, RawModifiersLeft); window.MouseUp(to, MouseButton.Left); Pump(window); }
    private static void Enter(RadialMenuViewModel vm, RadialMenuItem item) => typeof(RadialMenuViewModel)
        .GetMethod("TryEnterSubmenu", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(vm, new object[] { item });

    private sealed class Fixture : IDisposable
    {
        public const string GroupKey = "grp_layout_fixture";
        public const string Standalone = "zz_wheel_layout_standalone.jsx";
        private readonly string _previous = Environment.GetEnvironmentVariable("BMACHINE_APPDATA_ROOT")!;
        private readonly string _root = Path.Combine(Path.GetTempPath(), "bm-wheel-" + Guid.NewGuid().ToString("N"));
        private readonly List<string> _scripts = new();
        public string Metadata => Path.Combine(_root, "BMachine", "scripts.json");
        public string Groups => Path.Combine(_root, "BMachine", "__groups__.json");
        public string GroupsBefore { get; }

        public Fixture()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Metadata)!);
            Environment.SetEnvironmentVariable("BMACHINE_APPDATA_ROOT", _root);
            var files = new[] { "_zz_layout_A.jsx", "_zz_layout_B.jsx", "_zz_layout_C.jsx" };
            foreach (var f in files.Append(Standalone)) AddScript(f);
            // Build output can contain bundled scripts, but the fixture uses only its own aliases and members.
            var metadata = new Dictionary<string, ScriptConfig>();
            var scriptsRoot = Path.Combine(AppContext.BaseDirectory, "Scripts");
            foreach (var path in Directory.EnumerateFiles(scriptsRoot, "*", SearchOption.AllDirectories))
                metadata[Path.GetFileName(path)] = new() { Enabled = false };
            metadata["__tb_group__"] = new() { Enabled = false };
            metadata[GroupKey] = new() { Name = "Fixture Group", Order = 1 };
            metadata[Standalone] = new() { Name = "Solo", Order = 1 };
            metadata[files[0]] = new() { Name = "First Member", Code = "A" };
            metadata[files[1]] = new() { Name = "Middle Member", Code = "B" };
            metadata[files[2]] = new() { Name = "Last Member", Code = "C" };
            File.WriteAllText(Metadata, JsonSerializer.Serialize(metadata));
            GroupsBefore = JsonSerializer.Serialize(new[] { new RadialGroupConfig
            { Key = GroupKey, Name = "Outdated group name", Order = 40, Members = files.Reverse().Append("missing.jsx").ToList() } });
            File.WriteAllText(Groups, GroupsBefore);
        }
        public void AddScript(string name)
        {
            var dir = Path.Combine(AppContext.BaseDirectory, "Scripts", "Action");
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, name);
            using (var stream = new FileStream(path, FileMode.CreateNew)) { }
            _scripts.Add(path);
        }
        public void EnableScript(string name, int order)
        {
            var scripts = Path.Combine(AppContext.BaseDirectory, "Scripts");
            if (!File.Exists(Path.Combine(scripts, name)) && !File.Exists(Path.Combine(scripts, "Action", name)))
                AddScript(name);
            var aliases = JsonSerializer.Deserialize<Dictionary<string, ScriptConfig>>(File.ReadAllText(Metadata))!;
            aliases[name] = new() { Name = Path.GetFileNameWithoutExtension(name), Order = order };
            File.WriteAllText(Metadata, JsonSerializer.Serialize(aliases));
        }
        public async Task<SettingsViewModel> OpenSettings()
        {
            var vm = new SettingsViewModel(new FakeDatabase(), () => { }, null, new FakeNotificationService()) { SelectedMenuIndex = 4 };
            await vm.LoadAllScriptsAsync();
            vm.SwitchToScriptAction();
            return vm;
        }
        public void Dispose()
        {
            Environment.SetEnvironmentVariable("BMACHINE_APPDATA_ROOT", _previous);
            foreach (var path in _scripts) File.Delete(path);
            Directory.Delete(_root, true);
        }
    }
}
