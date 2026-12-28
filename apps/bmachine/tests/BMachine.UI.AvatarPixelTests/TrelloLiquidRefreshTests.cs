using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Themes.Fluent;
using Avalonia.VisualTree;
using BMachine.UI.ViewModels;
using BMachine.UI.Models;
using System.Reflection;
using BMachine.UI.RegressionTests;
using BMachine.UI.Views;
using CommunityToolkit.Mvvm.Input;
using Xunit;

namespace BMachine.UI.AvatarPixelTests;

public class TrelloLiquidRefreshTests
{
    private static void Flush(Window w) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); Dispatcher.UIThread.RunJobs(); }

    [AvaloniaFact]
    public void RefreshVisualStateMustBeBoundNotTimed()
    {
        Assert.NotNull(typeof(TrelloPullHeader).GetProperty("IsRefreshing"));
    }

    [AvaloniaFact]
    public async Task BusyLiquidMovesForRealBusyDurationAndIdleStaysQuiet()
    {
        var theme = await TestLicensedSakuga.CreateThemeAsync();
        await theme.SetApplicationStyleAsync("Sakuga", false);
        Application.Current!.Resources["SakugaMotion"] = "Full";
        Application.Current.Resources["SakugaReducedMotion"] = false;
        var header = new TrelloPullHeader();
        var w = new Window { Width = 180, Height = 120, Content = new StackPanel { Children = { header } } };
        byte[] Paint()
        {
            using var image = new RenderTargetBitmap(new PixelSize(180, 18)); image.Render(header);
            using var stream = new MemoryStream(); image.Save(stream); return stream.ToArray();
        }
        void Tick()
        {
            var scheduler = typeof(TrelloPullHeader).Assembly.GetType("BMachine.UI.Controls.SakugaScheduler")!;
            var actions = (System.Collections.IEnumerable)scheduler.GetField("Active", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
            foreach (var action in actions.Cast<Action>().ToArray()) action();
            Flush(w);
        }
        try
        {
            w.Show(); Flush(w);
            var idle = new DrawingGroup(); using (var dc = idle.Open()) header.Render(dc);
            var artwork = new DrawingGroup(); foreach (var d in idle.Children.Skip(1)) artwork.Children.Add(d);
            Assert.True(artwork.GetBounds().Width <= 36, $"Idle grip should be quiet, not {artwork.GetBounds()}");
            header.IsRefreshing = true; Flush(w); var first = Paint();
            await Task.Delay(180); Tick(); Assert.False(first.SequenceEqual(Paint()), "Real busy state must animate, not paint a static ring");
            await Task.Delay(1100); Tick(); Assert.True(header.IsRefreshing);
            var slow = Paint(); await Task.Delay(160); Tick(); Assert.False(slow.SequenceEqual(Paint()));
            header.IsRefreshing = false; await Task.Delay(350); Tick(); var settled = Paint();
            await Task.Delay(150); Tick(); Assert.True(settled.SequenceEqual(Paint()));
        }
        finally { w.Close(); await theme.SetApplicationStyleAsync("Default", false); }
    }

    public static IEnumerable<object[]> Matrix => from tab in new[] { 0, 1, 2 } from dark in new[] { false, true } from reduced in new[] { false, true } from embedded in new[] { false, true } select new object[] { tab, dark, reduced, embedded };

    [AvaloniaTheory, MemberData(nameof(Matrix))]
    public async Task ProductionHeadersKeepNativeRefreshLifecycle(int tab, bool dark, bool reduced, bool embedded)
    {
        var oldRoot = Environment.GetEnvironmentVariable("BMACHINE_APPDATA_ROOT");
        var root = Path.Combine(Environment.GetEnvironmentVariable("BMACHINE_LIQUID_TEST_ROOT") ?? AppContext.BaseDirectory, "liquid-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root); Environment.SetEnvironmentVariable("BMACHINE_APPDATA_ROOT", root);
        var db = new FakeDatabase();
        var theme = await TestLicensedSakuga.CreateThemeAsync(db);
        theme.SetTheme(dark ? BMachine.SDK.ThemeVariantType.Dark : BMachine.SDK.ThemeVariantType.Light);
        await theme.SetApplicationStyleAsync("Sakuga", false);
        var resources = Application.Current!.Resources;
        resources["SakugaMotion"] = "Full"; resources["SakugaReducedMotion"] = reduced;
        var oldFont = resources["FontPrimary"];
        resources["FontPrimary"] = new FontFamily("avares://BMachine.UI/Assets/Fonts#Inter");
        bool addConverter = !resources.ContainsKey("BoolToColorConverter");
        if (addConverter) resources["BoolToColorConverter"] = new BMachine.UI.Converters.BoolToColorConverter();
        var vm = new UnifiedTrelloViewModel(db, new EditingCardListViewModel(db), new RevisionCardListViewModel(db), new LateCardListViewModel(db)) { IsEmbedded = embedded };
        // Never start production pollers or use credentials. Exercise real compiled bindings and
        // RefreshActiveList routing; only its downstream HTTP command is an inert synthetic spy.
        foreach (var name in new[] { "_editingAutoRefreshStarted", "_revisionAutoRefreshStarted", "_lateAutoRefreshStarted" })
            typeof(UnifiedTrelloViewModel).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(vm, true);
        vm.SelectedTab = tab;
        var active = vm.ActiveViewModel;
        active.IsOnline = true; active.StatusMessage = "Synthetic fixture · no network";
        for (int i = 0; i < 5; i++) active.Cards.Add(new TrelloCard { Id = $"synthetic-card-{i}", Name = $"Synthetic production card {i}" });
        int calls = 0;
        var spy = new AsyncRelayCommand(() => { calls++; active.IsRefreshing = true; active.StatusMessage = "Refreshing synthetic list…"; return Task.CompletedTask; });
        var field = active.GetType().GetField("refreshCommand", BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.NotNull(field); field!.SetValue(active, spy);
        var view = new UnifiedTrelloView { DataContext = vm };
        var styles = Application.Current.Styles;
        var locator = new BMachine.UI.ViewLocator(); Application.Current.DataTemplates.Add(locator);
        var fluent = styles.OfType<FluentTheme>().ToArray(); foreach (var f in fluent) styles.Remove(f);
        var semi = new StyleInclude(new Uri("avares://BMachine.UI/")) { Source = new Uri("avares://Semi.Avalonia/Themes/Index.axaml") };
        var faces = new StyleInclude(new Uri("avares://BMachine.UI/")) { Source = new Uri("avares://BMachine.UI/Styles/SakugaControls.axaml") };
        styles.Insert(0, semi); styles.Add(faces);
        var w = new Window { Width = 720, Height = 480, Content = view };
        var dir = Environment.GetEnvironmentVariable("BMACHINE_LIQUID_EVIDENCE") ?? Path.Combine(root, "evidence");
        Directory.CreateDirectory(dir);
        byte[] Shot(string state)
        {
            Flush(w);
            var grip = view.FindControl<TrelloPullHeader>("Part_PullHeader")!;
            var paint = new DrawingGroup(); using (var dc = paint.Open()) grip.Render(dc);
            Assert.True(paint.GetBounds().Top >= 0 && paint.GetBounds().Bottom <= grip.Bounds.Height,
                $"Liquid paint {paint.GetBounds()} overflows reserved grip {grip.Bounds}");
            using var image = new RenderTargetBitmap(PixelSize.FromSize(w.ClientSize, 1)); image.Render(w);
            using var bytes = new MemoryStream(); image.Save(bytes);
            File.WriteAllBytes(Path.Combine(dir, $"liquid-{tab}-{(embedded ? "embedded" : "standalone")}-{(dark ? "dark" : "light")}-{(reduced ? "reduced" : "full")}-{state}.png"), bytes.ToArray());
            return bytes.ToArray();
        }
        try
        {
            w.Show(); Flush(w);
            var header = view.FindControl<TrelloPullHeader>("Part_PullHeader")!;
            var top = view.FindControl<Button>("Part_TopRefresh")!;
            var bottom = view.FindControl<Button>("Part_BottomRefresh")!;
            Assert.Same(vm.RefreshActiveListCommand, header.Command);
            Assert.Same(header.Command, top.Command); Assert.Same(header.Command, bottom.Command);
            Assert.True(header.IsEffectivelyVisible); Assert.Equal(18, header.Height);
            var idle = Shot("idle");
            Point Start() => header.TranslatePoint(new Point(header.Bounds.Width / 2, 8), w)!.Value;
            var p = Start(); w.MouseDown(p, MouseButton.Left); w.MouseMove(p + new Vector(0, 24)); Flush(w);
            Assert.Equal("Keep pulling ↓", header.PullHint); Assert.Equal(0, calls);
            var pulling = Shot("pull"); Assert.False(idle.SequenceEqual(pulling));
            if (reduced) Assert.Equal(18, header.Height); else Assert.True(header.Height > 18);
            w.MouseUp(p + new Vector(0, 24), MouseButton.Left); Flush(w);
            Assert.Equal(0, calls); Assert.Equal(18, header.Height); Assert.Equal("Pull to refresh ↓", header.PullHint);
            Shot("cancel");
            p = Start(); w.MouseDown(p, MouseButton.Left); w.MouseMove(p + new Vector(0, 65)); Flush(w);
            Assert.Equal("Release to refresh", header.PullHint); Assert.Equal(0, calls); Shot("threshold");
            w.MouseUp(p + new Vector(0, 65), MouseButton.Left); Flush(w);
            Assert.Equal(1, calls); Assert.True(header.IsRefreshing); Assert.False(header.IsEnabled);
            Assert.False(top.IsEnabled); Assert.False(bottom.IsEnabled); Assert.Equal("Refreshing…", header.PullHint);
            Shot("refreshing");
            Assert.DoesNotContain(view.GetVisualDescendants().OfType<ProgressBar>(), b => b.IsEffectivelyVisible && b.Height == 2);
            await Task.Delay(650); Flush(w); Assert.True(header.IsRefreshing); Assert.Equal("Refreshing…", header.PullHint);
            w.MouseUp(p + new Vector(0, 65), MouseButton.Left); Assert.Equal(1, calls);
            // An error is the real VM status channel, never an invented "Updated"/success label.
            active.StatusMessage = "Refresh failed: synthetic offline error"; active.IsRefreshing = false; Flush(w);
            Assert.False(header.IsRefreshing); Assert.True(header.IsEnabled);
            Assert.Equal("Pull to refresh ↓", header.PullHint);
            Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), b => b.Text == active.StatusMessage);
            Shot("error");
            // Keyboard/button fallback still reaches the original native route exactly once.
            var button = embedded ? bottom : top;
            Assert.True(button.Focus()); w.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None); w.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None); Flush(w);
            Assert.Equal(2, calls); Assert.True(active.IsRefreshing);
            Assert.Equal(!reduced, header.IsScheduled); Shot("button-busy");
            if (tab == 0 && dark && !reduced)
                for (int frame = 0; frame < 6; frame++)
                {
                    await Task.Delay(100);
                    typeof(TrelloPullHeader).GetMethod("Frame", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(header, null);
                    Shot($"motion-{frame}");
                }
            // At the narrow production width, all liquid paint stays in its reserved row.
            w.Width = 360; Flush(w); Shot("button-busy-narrow");
            Assert.Equal(18, header.Height);
            Assert.Single(view.GetVisualDescendants().Where(c => c is EditingCardListView or RevisionCardListView or LateCardListView));
            Assert.Equal(5, view.GetVisualDescendants().OfType<TextBlock>().Count(c => c.Text?.StartsWith("Synthetic production card ") == true && c.IsEffectivelyVisible));
            w.Width = 720; Flush(w);
            active.IsRefreshing = false; active.StatusMessage = "Synthetic fixture ready"; Flush(w); Shot("settled");
            var center = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), w)!.Value;
            w.MouseDown(center, MouseButton.Left); w.MouseUp(center, MouseButton.Left); Flush(w);
            Assert.Equal(3, calls); Assert.True(header.IsRefreshing); Shot("click-busy");
            active.IsRefreshing = false; active.StatusMessage = "Refresh canceled"; Flush(w); Shot("canceled-busy");
            // Background refresh has no button gesture and dispatches no additional command.
            active.IsRefreshing = true; Flush(w); Assert.Equal(3, calls); Assert.True(header.IsRefreshing);
            Shot("auto-busy"); active.IsRefreshing = false; Flush(w);
            foreach (var fallback in new[] { "Default", "Ink" })
            {
                await theme.SetApplicationStyleAsync(fallback, false); Flush(w);
                Assert.False(header.IsVisible); Assert.True(button.IsEffectivelyVisible);
                Assert.Same(vm.RefreshActiveListCommand, top.Command);
                int before = calls;
                Assert.True(button.Focus()); w.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None); w.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None); Flush(w);
                Assert.Equal(before + 1, calls); Assert.True(active.IsRefreshing);
                Assert.Contains(view.GetVisualDescendants().OfType<ProgressBar>(), b => b.IsEffectivelyVisible && b.Height == 2);
                active.IsRefreshing = false; Flush(w); Shot(fallback.ToLowerInvariant());
            }
        }
        finally
        {
            w.Close(); Application.Current.DataTemplates.Remove(locator); styles.Remove(faces); styles.Remove(semi); foreach (var f in fluent) styles.Insert(0, f);
            resources["FontPrimary"] = oldFont; resources["SakugaReducedMotion"] = false;
            if (addConverter) resources.Remove("BoolToColorConverter");
            await theme.SetApplicationStyleAsync("Default", false);
            Environment.SetEnvironmentVariable("BMACHINE_APPDATA_ROOT", oldRoot);
        }
    }

    [AvaloniaTheory]
    [InlineData("reduced")][InlineData("off")][InlineData("theme")][InlineData("hidden")][InlineData("detach")]
    public async Task BusyAnimationCleansUpWithoutACompletionOrCommand(string interruption)
    {
        var theme = await TestLicensedSakuga.CreateThemeAsync(); await theme.SetApplicationStyleAsync("Sakuga", false);
        var resources = Application.Current!.Resources;
        resources["SakugaMotion"] = "Full"; resources["SakugaReducedMotion"] = false;
        int calls = 0;
        var header = new TrelloPullHeader { Command = new RelayCommand(() => calls++), IsRefreshing = true };
        var panel = new StackPanel { Children = { header } };
        var w = new Window { Width = 180, Height = 120, Content = panel };
        try
        {
            w.Show(); Flush(w); Assert.True(header.IsScheduled);
            switch (interruption)
            {
                case "reduced": resources["SakugaReducedMotion"] = true; break;
                case "off": resources["SakugaMotion"] = "Off"; break;
                case "theme": await theme.SetApplicationStyleAsync("Default", false); break;
                case "hidden": header.IsVisible = false; break;
                case "detach": panel.Children.Remove(header); break;
            }
            Flush(w); Assert.False(header.IsScheduled); Assert.True(header.IsRefreshing); Assert.Equal(0, calls);
            Assert.Equal(18, header.Height);
        }
        finally { w.Close(); resources["SakugaMotion"] = "Full"; resources["SakugaReducedMotion"] = false; await theme.SetApplicationStyleAsync("Default", false); }
    }

    [AvaloniaTheory]
    [InlineData("Default", "Full")]
    [InlineData("Ink", "Full")]
    [InlineData("Sakuga", "Off")]
    public async Task ExistingStylesAndMotionOffRetainNativeSemantics(string style, string motion)
    {
        var theme = await TestLicensedSakuga.CreateThemeAsync(); await theme.SetApplicationStyleAsync(style, false);
        Application.Current!.Resources["SakugaMotion"] = motion;
        int calls = 0;
        var h = new TrelloPullHeader { Command = new RelayCommand(() => calls++), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
        var w = new Window { Width = 420, Height = 240, Content = h };
        try
        {
            w.Show(); Flush(w); var p = new Point(100, 8);
            w.MouseDown(p, MouseButton.Left); w.MouseMove(p + new Vector(0, 65));
            Assert.Equal(18, h.Height);
            w.MouseUp(p + new Vector(0, 65), MouseButton.Left);
            Assert.Equal(style == "Sakuga" ? 1 : 0, calls);
            Assert.DoesNotContain(w.GetVisualDescendants(), c => c.GetType().Name == "TrelloSakugaBeat");
        }
        finally { w.Close(); Application.Current.Resources["SakugaMotion"] = "Full"; await theme.SetApplicationStyleAsync("Default", false); }
    }

    [AvaloniaTheory]
    [InlineData("disable")][InlineData("capture")][InlineData("detach")][InlineData("command")][InlineData("theme")][InlineData("reduced")]
    public async Task InterruptedPullNeverDispatches(string interruption)
    {
        var theme = await TestLicensedSakuga.CreateThemeAsync(); await theme.SetApplicationStyleAsync("Sakuga", false);
        int calls = 0;
        var h = new TrelloPullHeader { Command = new RelayCommand(() => calls++), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
        var other = new Button { Content = "Other", VerticalAlignment = Avalonia.Layout.VerticalAlignment.Bottom };
        var panel = new Panel(); panel.Children.Add(h); panel.Children.Add(other);
        IPointer? pointer = null;
        h.AddHandler(InputElement.PointerPressedEvent, (object? s, PointerPressedEventArgs e) => pointer = e.Pointer, Avalonia.Interactivity.RoutingStrategies.Tunnel, true);
        var w = new Window { Width = 420, Height = 240, Content = panel };
        try
        {
            w.Show(); Flush(w); var p = new Point(100, 8);
            w.MouseDown(p, MouseButton.Left); w.MouseMove(p + new Vector(0, 65));
            Assert.Equal("Release to refresh", h.PullHint);
            switch (interruption)
            {
                case "disable": h.IsEnabled = false; break;
                case "capture": Assert.NotNull(pointer); pointer!.Capture(other); break;
                case "detach": panel.Children.Remove(h); break;
                case "command": h.Command = new RelayCommand(() => calls++); break;
                case "theme": await theme.SetApplicationStyleAsync("Default", false); break;
                case "reduced": Application.Current!.Resources["SakugaReducedMotion"] = true; break;
            }
            Assert.Equal(18, h.Height);
            w.MouseUp(p + new Vector(0, 65), MouseButton.Left); Flush(w);
            Assert.Equal(0, calls); Assert.Equal(18, h.Height);
        }
        finally { w.Close(); Application.Current!.Resources["SakugaReducedMotion"] = false; await theme.SetApplicationStyleAsync("Default", false); }
    }

    [AvaloniaFact]
    public async Task EscapeCancelsAnArmedPullWithoutExecutingRefresh()
    {
        var theme = await TestLicensedSakuga.CreateThemeAsync();
        await theme.SetApplicationStyleAsync("Sakuga", false);
        int calls = 0;
        var header = new TrelloPullHeader { Command = new RelayCommand(() => calls++), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
        var w = new Window { Width = 420, Height = 240, Content = header };
        try
        {
            w.Show(); Flush(w);
            Assert.True(header.Focusable);
            var p = header.TranslatePoint(new Point(100, 8), w)!.Value;
            w.MouseDown(p, MouseButton.Left); w.MouseMove(p + new Vector(0, 65));
            w.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None); w.KeyReleaseQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            w.MouseUp(p + new Vector(0, 65), MouseButton.Left);
            Assert.Equal(0, calls); Assert.Equal(18, header.Height);
        }
        finally { w.Close(); await theme.SetApplicationStyleAsync("Default", false); }
    }
}
