using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BMachine.UI.Models;
using BMachine.UI.RegressionTests;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.AvatarPixelTests;

public class TrelloBulkToolbarTests : IDisposable
{
    private readonly string? _oldRoot = Environment.GetEnvironmentVariable("BMACHINE_APPDATA_ROOT");
    private readonly string _root = Path.Combine(Path.GetTempPath(), "toolbar-containment-" + Guid.NewGuid().ToString("N"));
    public TrelloBulkToolbarTests() {
        Directory.CreateDirectory(_root);
        Environment.SetEnvironmentVariable("BMACHINE_APPDATA_ROOT", _root);
    }
    public void Dispose() {
        Environment.SetEnvironmentVariable("BMACHINE_APPDATA_ROOT", _oldRoot);
        try { Directory.Delete(_root, true); } catch { }
    }
    static StyleInclude Include(string path) => new(new Uri("avares://BMachine.UI/")) { Source = new Uri(path) };
    static void Flush(Window w) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); Dispatcher.UIThread.RunJobs(); }
    static Color ColorOf(object? brush) => Assert.IsAssignableFrom<ISolidColorBrush>(brush).Color;

    [AvaloniaTheory]
    [InlineData(false, 320)][InlineData(true, 320)][InlineData(false, 920)][InlineData(true, 920)]
    [InlineData(false, 280)][InlineData(true, 280)][InlineData(false, 300)][InlineData(true, 300)]
    public async Task SelectionReplacesTabsWithoutLosingActions(bool light, int width)
    {
        var db = new FakeDatabase();
        var theme = await TestLicensedSakuga.CreateThemeAsync(db);
        theme.SetTheme(light ? BMachine.SDK.ThemeVariantType.Light : BMachine.SDK.ThemeVariantType.Dark);
        await theme.SetApplicationStyleAsync("Sakuga", false);
        var list = new EditingCardListViewModel(db) { IsOnline = true };
        var regular = new TrelloCard { Id = "qa-1", Name = "Cover artwork" };
        var manual = new TrelloCard { Id = "qa-2", Name = "Manual proof", IsManual = true };
        list.Cards.Add(regular); list.Cards.Add(manual);
        var view = new UnifiedTrelloView { DataContext = new UnifiedTrelloViewModel(db, list, new RevisionCardListViewModel(db), new LateCardListViewModel(db)) };
        var resources = Application.Current!.Resources;
        var oldFont = resources["FontPrimary"];
        resources["FontPrimary"] = new FontFamily("avares://BMachine.UI/Assets/Fonts#Inter");
        bool addedConverter = !resources.ContainsKey("BoolToColorConverter");
        if (addedConverter) resources["BoolToColorConverter"] = new BMachine.UI.Converters.BoolToColorConverter();
        var w = new Window { Width = width, Height = 420, Content = view };
        var semi = Include("avares://Semi.Avalonia/Themes/Index.axaml");
        var faces = Include("avares://BMachine.UI/Styles/SakugaControls.axaml");
        var styles = Application.Current!.Styles; styles.Insert(1, semi); styles.Add(faces);
        try
        {
            w.Show(); Flush(w);
            var tab = view.GetVisualDescendants().OfType<RadioButton>().First(b => b.GroupName == "TrelloBoardTabs");
            Assert.True(tab.IsEffectivelyVisible);
            regular.IsSelected = true; list.SelectionChangedCommand.Execute(null); Flush(w);
            Assert.False(tab.IsEffectivelyVisible);
            var check = view.GetVisualDescendants().OfType<ToggleButton>().Single(b => b.Command == list.ToggleSelectAllCardsCommand);
            var frame = check.GetVisualAncestors().OfType<Border>().First();
            Assert.Equal(new Thickness(2), frame.BorderThickness);
            var buttons = frame.GetVisualDescendants().OfType<Button>().ToArray();
            var acc = buttons.Single(b => b.Command == list.BatchAccCommand);
            var move = buttons.Single(b => b.Command == list.ShowBatchMovePanelCommand);
            var unlink = buttons.Single(b => b.Command == list.BatchUnlinkCommand);
            ContentPresenter Face(Button b) => b.GetVisualDescendants().OfType<ContentPresenter>().First(c => c.Name == "PART_ContentPresenter");
            Assert.True(acc.IsEffectivelyVisible); Assert.False(unlink.IsEffectivelyVisible);
            Assert.Equal(ColorOf(acc.FindResource("ButtonPrimaryBackgroundBrush")), ColorOf(Face(acc).Background));
            Assert.NotEqual(ColorOf(Face(acc).Background), ColorOf(Face(move).Background));
            var mark = check.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single(x => x.Name == "CheckMark");
            Assert.False(mark.IsVisible);
            void Capture(string state) {
                if (Environment.GetEnvironmentVariable("BMACHINE_TOOLBAR_EVIDENCE") is not {} dir) return;
                if (state == "regular" || state == "mixed") {
                    // Let decorative click lettering expire on its real clock, then pump the
                    // production scheduler (headless dispatcher timers do not reliably tick).
                    Thread.Sleep(2200);
                    var scheduler = typeof(BMachine.UI.Controls.SakugaPressVisual).Assembly.GetType("BMachine.UI.Controls.SakugaScheduler")!;
                    var callbacks = (IEnumerable<Action>)scheduler.GetField("Active", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
                    foreach (var callback in callbacks.ToArray()) callback();
                    Flush(w);
                }
                Directory.CreateDirectory(dir);
                var origin = frame.TranslatePoint(default, w)!.Value;
                File.WriteAllText(Path.Combine(dir, $"toolbar-{(light ? "light" : "dark")}-{width}-{state}.bounds.json"),
                    System.Text.Json.JsonSerializer.Serialize(new { x = origin.X, y = origin.Y, width = frame.Bounds.Width, height = frame.Bounds.Height }));
                using var bmp = new RenderTargetBitmap(PixelSize.FromSize(w.Bounds.Size, 1)); bmp.Render(w);
                bmp.Save(Path.Combine(dir, $"toolbar-{(light ? "light" : "dark")}-{width}-{state}.png"));
                if (state == "regular" || state == "mixed") {
                    // Raster differential catches italic glyph ink / template paint extending
                    // beyond layout bounds. Opacity keeps the exact same measured row.
                    var actions = new Button[] { check, unlink, acc, move }.Where(b => b.IsEffectivelyVisible).ToArray();
                    var opacities = actions.Select(b => b.Opacity).ToArray();
                    using var referenceBytes = new MemoryStream(); bmp.Save(referenceBytes);
                    using var reference = SkiaSharp.SKBitmap.Decode(referenceBytes.ToArray());
                    foreach (var action in actions) action.Opacity = 0;
                    using var empty = new RenderTargetBitmap(PixelSize.FromSize(w.Bounds.Size, 1)); empty.Render(w);
                    for (int i = 0; i < actions.Length; i++) actions[i].Opacity = opacities[i];
                    using var emptyBytes = new MemoryStream(); empty.Save(emptyBytes);
                    using var background = SkiaSharp.SKBitmap.Decode(emptyBytes.ToArray());
                    int count = 0, left = reference.Width, top = reference.Height, right = 0, bottom = 0;
                    for (int y = 0; y < reference.Height; y++) for (int x = 0; x < reference.Width; x++) {
                        if (reference.GetPixel(x,y) == background.GetPixel(x,y)) continue;
                        count++; left = Math.Min(left,x); top = Math.Min(top,y); right = Math.Max(right,x); bottom = Math.Max(bottom,y);
                        Assert.InRange(x + .5, origin.X + frame.BorderThickness.Left + 3, origin.X + frame.Bounds.Width - frame.BorderThickness.Right - 3);
                        Assert.InRange(y + .5, origin.Y + frame.BorderThickness.Top + 3, origin.Y + frame.Bounds.Height - frame.BorderThickness.Bottom - 3);
                    }
                    Assert.True(count > 500);
                    File.WriteAllText(Path.Combine(dir, $"raster-{(light ? "light" : "dark")}-{width}-{state}.json"),
                        System.Text.Json.JsonSerializer.Serialize(new { changedPixels = count, left, top, right, bottom }));
                }
            }
            var minimumClearance = new Dictionary<string, double>();
            void AssertContained(string state) {
                if ((state == "regular" || state == "mixed") && Environment.GetEnvironmentVariable("BMACHINE_TOOLBAR_EVIDENCE") is {} dir) {
                    Directory.CreateDirectory(dir);
                    File.AppendAllText(Path.Combine(dir, "bounds.txt"), $"{light}/{width}/{state} frame={frame.Bounds} padding={frame.Padding}\n" + string.Join("\n", frame.GetVisualDescendants().OfType<Control>().Where(c => c is Button || c is TextBlock).Select(c => $"{c.GetType().Name} {(c as TextBlock)?.Text} visible={c.IsEffectivelyVisible} bounds={c.Bounds} desired={c.DesiredSize} at={c.TranslatePoint(default, frame)}")) + "\n");
                }
                var inner = new Rect(frame.BorderThickness.Left + 3, frame.BorderThickness.Top + 3,
                    frame.Bounds.Width - frame.BorderThickness.Left - frame.BorderThickness.Right - 6,
                    frame.Bounds.Height - frame.BorderThickness.Top - frame.BorderThickness.Bottom - 6);
                Assert.False(frame.ClipToBounds);
                var frameOrigin = frame.TranslatePoint(default, w)!.Value;
                Assert.InRange(frameOrigin.X, 0, w.Bounds.Width - frame.Bounds.Width);
                var visibleButtons = new Button[] { check, unlink, acc, move }.Where(b => b.IsEffectivelyVisible).ToArray();
                var centerY = move.TranslatePoint(new Point(0, move.Bounds.Height / 2), frame)!.Value.Y;
                foreach (var b in visibleButtons)
                    Assert.InRange(b.TranslatePoint(new Point(0, b.Bounds.Height / 2), frame)!.Value.Y, centerY - 2, centerY + 2);
                foreach (var button in new Button[] { check, unlink, acc, move }.Where(b => b.IsEffectivelyVisible)) {
                    foreach (var visual in button.GetVisualDescendants().Prepend(button).Where(v => v.IsEffectivelyVisible)) {
                        if (visual is not ContentPresenter && visual is not TextBlock && visual != button) continue;
                        foreach (var p in new[] { new Point(), new Point(visual.Bounds.Width, 0), new Point(0, visual.Bounds.Height), new Point(visual.Bounds.Width, visual.Bounds.Height) }) {
                            var actual = visual.TranslatePoint(p, frame)!.Value;
                            var clearance = new[] { actual.X - frame.BorderThickness.Left,
                                actual.Y - frame.BorderThickness.Top,
                                frame.Bounds.Width - frame.BorderThickness.Right - actual.X,
                                frame.Bounds.Height - frame.BorderThickness.Bottom - actual.Y }.Min();
                            minimumClearance[state] = Math.Min(minimumClearance.GetValueOrDefault(state, double.MaxValue), clearance);
                            Assert.True(inner.Contains(actual), $"{state}/{width}: {button.Classes} {visual.GetType().Name} corner {actual} outside inner frame {inner}");
                        }
                    }
                    foreach (var text in button.GetVisualDescendants().OfType<TextBlock>()) {
                        Assert.Equal(TextTrimming.None, text.TextTrimming);
                        Assert.True(text.Bounds.Width + .1 >= text.TextLayout.Width, $"{state}: truncated {text.Text}");
                        Assert.True(text.Bounds.Height + .1 >= text.TextLayout.Height, $"{state}: truncated height {text.Text}");
                    }
                }
            }
            AssertContained("regular");
            Capture("regular");
            void ExerciseMotion(string selection) {
                resources["SakugaMotion"] = "Full"; resources["SakugaReducedMotion"] = false;
                check.Transitions = null;
                w.MouseMove(check.TranslatePoint(new Point(check.Bounds.Width / 2, check.Bounds.Height / 2), w)!.Value);
                Flush(w); AssertContained(selection + "-select-hover");
                foreach (var button in new[] { unlink, acc, move }.Where(b => b.IsEffectivelyVisible)) {
                    var command = button.Command;
                    var inert = button.Bind(Button.CommandProperty, new Avalonia.Data.Binding { Source = new CommunityToolkit.Mvvm.Input.RelayCommand(() => {}) });
                    var point = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), w)!.Value;
                    // Disable only time interpolation so pointer-over target geometry is deterministic;
                    // the real Sakuga spring is stepped through every 8 ms below.
                    button.Transitions = null;
                    w.MouseMove(point); Flush(w); AssertContained(selection + "-hover");
                    Capture(selection + "-" + (button == acc ? "acc" : button == move ? "move" : "unlink") + "-hover");
                    w.MouseDown(point, MouseButton.Left); Flush(w); Assert.True(button.IsPressed);
                    var type = typeof(BMachine.UI.Controls.SakugaPressVisual);
                    var table = type.GetField("States", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
                    object?[] args = { button, null };
                    Assert.True((bool)table.GetType().GetMethod("TryGetValue")!.Invoke(table, args)!);
                    var state = args[1]!;
                    var step = state.GetType().GetMethod("Step", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
                    for (int i = 0; i < 80; i++) { step.Invoke(state, new object[] { .008 }); AssertContained(selection + "-held"); }
                    Capture(selection + "-" + (button == acc ? "acc" : button == move ? "move" : "unlink") + "-pressed");
                    w.MouseUp(point, MouseButton.Left); Flush(w);
                    for (int i = 0; i < 180; i++) {
                        step.Invoke(state, new object[] { .008 }); AssertContained(selection + "-rebound");
                        if (i == 25) Capture(selection + "-" + (button == acc ? "acc" : button == move ? "move" : "unlink") + "-rebound");
                    }
                    w.MouseMove(new Point(1, 400)); Flush(w);
                    inert.Dispose();
                    button.Bind(Button.CommandProperty, new Avalonia.Data.Binding { Source = command });
                }
            }
            ExerciseMotion("regular");
            Assert.False(check.IsChecked); Assert.True(check.Focus(NavigationMethod.Tab));
            void Space() { w.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None); w.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None); Flush(w); }
            Space(); Assert.True(check.IsChecked); Assert.True(manual.IsSelected); Assert.True(unlink.IsEffectivelyVisible);
            foreach (var button in new[] { check, unlink, acc, move }) {
                var x = button.TranslatePoint(default, w)!.Value.X;
                Assert.InRange(x, 0, w.Bounds.Width - button.Bounds.Width);
            }
            Assert.True(mark.IsEffectivelyVisible);
            AssertContained("mixed");
            Capture("mixed");
            ExerciseMotion("mixed");
            if (Environment.GetEnvironmentVariable("BMACHINE_TOOLBAR_EVIDENCE") is {} evidence)
                File.WriteAllText(Path.Combine(evidence, $"clearance-{(light ? "light" : "dark")}-{width}.json"),
                    System.Text.Json.JsonSerializer.Serialize(minimumClearance, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
            Assert.True(check.Focus(NavigationMethod.Tab));
            Space(); Assert.False(check.IsChecked); Assert.False(regular.IsSelected); Assert.False(manual.IsSelected);
            Assert.True(tab.IsEffectivelyVisible); Assert.False(frame.IsEffectivelyVisible);
            manual.IsSelected = true; list.SelectionChangedCommand.Execute(null); list.IsOnline = false; Flush(w);
            Assert.False(acc.IsEffectivelyVisible); Assert.True(unlink.IsEffectivelyVisible); Assert.False(move.IsEnabled);
            foreach (var style in new[] { "Ink", "Default" }) {
                await theme.SetApplicationStyleAsync(style, false); Flush(w);
                Assert.Equal(new Thickness(1), frame.BorderThickness);
            }
        }
        finally {
            w.Close(); styles.Remove(faces); styles.Remove(semi);
            resources["FontPrimary"] = oldFont;
            if (addedConverter) resources.Remove("BoolToColorConverter");
            await theme.SetApplicationStyleAsync("Default", false);
        }
    }
}
