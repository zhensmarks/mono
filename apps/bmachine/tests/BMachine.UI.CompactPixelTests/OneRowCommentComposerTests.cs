using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BMachine.UI.Views;
using BMachine.UI.RegressionTests;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Xunit;

namespace BMachine.UI.CompactPixelTests;

[Collection("BeamComposer")]
public class OneRowCommentComposerTests
{
    // Deliberately not a production VM: no board requests, OS pickers or clipboard access.
    public sealed class Draft : ObservableObject
    {
        string text = "";
        public string NewCommentText { get => text; set => SetProperty(ref text, value); }
        public bool IsCommentPanelOpen => true;
        public bool IsAddManualPanelOpen => false;
        public bool IsPanelHostedExternally => false;
        public bool IsAnyPanelOpen => true;
        public bool IsLoadingComments => false;
        public bool IsDetailPanelOpen => false;
        public bool IsChecklistPanelOpen => false;
        public bool IsMovePanelOpen => false;
        public bool IsAttachmentPanelOpen => false;
        public bool HasPendingAttachments => false;
        public bool IsPresetPanelOpen => false;
        public bool IsMentionPopupOpen => false;
        public bool ShowActivity => false;
        public object SelectedCard => new { Name = "Offline composer verification", HasEventDate = false };
        public int Sends, Attaches, Presets;
        public RelayCommand SendCommentCommand { get; }
        public RelayCommand AddAttachmentCommand { get; }
        public RelayCommand TogglePresetPanelCommand { get; }
        public Draft()
        {
            SendCommentCommand = new(() => Sends++);
            AddAttachmentCommand = new(() => Attaches++);
            TogglePresetPanelCommand = new(() => Presets++);
        }
    }
    public static IEnumerable<object[]> Cases => from host in new[] { "panel", "window", "Editing", "Revision", "Late" }
        from width in new[] { 240, 320, 520 } from dark in new[] { true, false }
        from sakuga in new[] { false, true } select new object[] { host, width, dark, sakuga };
    static void Flush(Window w) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); Dispatcher.UIThread.RunJobs(); }
    [AvaloniaTheory, MemberData(nameof(Cases))]
    public async Task ProductionComposerIsOneCompactRow(string host, int width, bool dark, bool sakuga)
    {
        var old = Environment.GetEnvironmentVariable("BMACHINE_APPDATA_ROOT");
        var root = Path.Combine(Path.GetTempPath(), "one-row-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root); Environment.SetEnvironmentVariable("BMACHINE_APPDATA_ROOT", root);
        var theme = await TestLicensedSakuga.CreateThemeAsync();
        theme.SetTheme(dark ? BMachine.SDK.ThemeVariantType.Dark : BMachine.SDK.ThemeVariantType.Light);
        await theme.SetApplicationStyleAsync(sakuga ? "Sakuga" : "Default", false);
        var style = new StyleInclude(new Uri("avares://BMachine.UI/")) { Source = new Uri("avares://BMachine.UI/Styles/SakugaControls.axaml") };
        var semi = new StyleInclude(new Uri("avares://BMachine.UI/")) { Source = new Uri("avares://Semi.Avalonia/Themes/Index.axaml") };
        Application.Current!.Styles.Add(semi);
        var previousFont = Application.Current.Resources["FontPrimary"];
        Application.Current.Resources["FontPrimary"] = new Avalonia.Media.FontFamily("avares://BMachine.UI/Assets/Fonts#Inter");
        Application.Current.Styles.Add(style);
        var vm = new Draft();
        Control view = host switch { "panel" => new CardDetailPanelHost(), "window" => new CommentWindow(),
            "Editing" => new EditingCardListView(), "Late" => new LateCardListView(), _ => new RevisionCardListView() };
        view.Resources["BoolToColorConverter"] = new BMachine.UI.Converters.BoolToColorConverter();
        view.DataContext = vm;
        var window = view as Window ?? new Window { Content = view };
        window.Width = width; window.Height = 540;
        try
        {
            window.Show(); Flush(window);
            T Named<T>(string name) where T : Control => view.GetVisualDescendants().OfType<T>().First(c => c.Name == name && c.IsEffectivelyVisible);
            var box = Named<TextBox>("Part_CommentTextBox");
            var send = Named<TrelloLaunchButton>("Part_LaunchComment");
            var attach = view.GetVisualDescendants().OfType<Button>().Single(b => Equals(ToolTip.GetTip(b), "Attach Image") && b.IsEffectivelyVisible);
            var preset = view.GetVisualDescendants().OfType<Button>().Single(b => Equals(ToolTip.GetTip(b), "Quick Replies"));
            var row = box.GetVisualAncestors().OfType<Grid>().First();
            Assert.True(box.IsEffectivelyVisible);
            if (sakuga)
            {
                var frame = box.GetVisualAncestors().OfType<Border>().FirstOrDefault(b => b.Classes.Contains("beamComposer"));
                Assert.NotNull(frame);
                Assert.NotNull(frame.Background);
                var face = send.GetVisualDescendants().OfType<Border>().SingleOrDefault(b => b.Name == "ComposerActionFace");
                Assert.NotNull(face);
                Assert.Equal(new CornerRadius(18), face.CornerRadius);
                Assert.Equal(((Avalonia.Media.ISolidColorBrush)frame.FindResource("SakugaInkBrush")!).Color,
                    Assert.IsAssignableFrom<Avalonia.Media.ISolidColorBrush>(face.Background).Color);
                foreach (var action in new Control[] { box, attach, preset, send })
                {
                    var p = action.TranslatePoint(default, frame)!.Value;
                    Assert.InRange(p.X, 3.9, frame.Bounds.Width - action.Bounds.Width - 3.9);
                    Assert.InRange(p.Y, 3.9, frame.Bounds.Height - action.Bounds.Height - 3.9);
                    Assert.Equal(1, action.Opacity);
                    var screen = action.TranslatePoint(default, window)!.Value;
                    Assert.InRange(screen.X, 0, window.Bounds.Width - action.Bounds.Width + 0.1);
                }
            }
            foreach (var text in new[] { "", "A short comment", string.Concat(Enumerable.Repeat("Long unbroken single line ", 30)) })
            {
                vm.NewCommentText = text; Flush(window);
                Assert.InRange(row.Bounds.Height, 36, 40);
                Assert.Equal(0, box.MinWidth);
                var previousRight = 0.0;
                foreach (var c in new Control[] { box, attach, preset, send })
                {
                    var p = c.TranslatePoint(default, row)!.Value;
                    Assert.InRange(p.X, previousRight - 0.1, row.Bounds.Width);
                    Assert.InRange(p.X + c.Bounds.Width, 0, row.Bounds.Width + 0.1);
                    Assert.InRange(p.Y + c.Bounds.Height / 2, 17.9, 22.1);
                    previousRight = p.X + c.Bounds.Width;
                }
            }
            var evidence = Environment.GetEnvironmentVariable("BMACHINE_VIEW_EVIDENCE");
            void Save(string suffix)
            {
                if (evidence is null) return;
                Directory.CreateDirectory(evidence);
                using var bmp = new RenderTargetBitmap(new PixelSize(width, 540));
                bmp.Render(window); bmp.Save(Path.Combine(evidence, $"one-row-{host}-{width}-{(dark ? "dark" : "light")}-{sakuga}-{suffix}.png"));
            }
            Save("single");
            if (sakuga)
            {
                var frame = box.GetVisualAncestors().OfType<Border>().First(b => b.Classes.Contains("beamComposer"));
                foreach (var action in new Control[] { attach, preset, send })
                {
                    var center = action.TranslatePoint(new Point(action.Bounds.Width / 2, action.Bounds.Height / 2), window)!.Value;
                    window.MouseMove(center); Flush(window); Save("hover-" + Grid.GetColumn(action));
                    window.MouseDown(center, Avalonia.Input.MouseButton.Left); Flush(window); Save("held-" + Grid.GetColumn(action));
                    foreach (var corner in new[] { new Point(), new Point(action.Bounds.Width, 0), new Point(0, action.Bounds.Height), new Point(action.Bounds.Width, action.Bounds.Height) })
                    {
                        var point = action.TranslatePoint(corner, frame)!.Value;
                        Assert.InRange(point.X, 3.9, frame.Bounds.Width - 3.9);
                        Assert.InRange(point.Y, 3.9, frame.Bounds.Height - 3.9);
                    }
                    Assert.Equal(1, action.Opacity);
                    window.MouseUp(center, Avalonia.Input.MouseButton.Left); Flush(window);
                }
                vm.Sends = vm.Attaches = vm.Presets = 0;
            }
            vm.NewCommentText = "First line\nSecond line\nThird line"; Flush(window);
            Assert.InRange(row.Bounds.Height, 41, 120);
            Assert.InRange(send.TranslatePoint(default, row)!.Value.Y, 0, row.Bounds.Height - 36);
            Save("multiline");
            vm.NewCommentText = "First line"; Flush(window); box.Focus(); box.CaretIndex = box.Text!.Length;
            window.KeyPressQwerty(Avalonia.Input.PhysicalKey.Enter, Avalonia.Input.RawInputModifiers.Shift);
            window.KeyReleaseQwerty(Avalonia.Input.PhysicalKey.Enter, Avalonia.Input.RawInputModifiers.Shift);
            window.KeyTextInput("Second line"); Flush(window);
            Assert.Contains("\n", vm.NewCommentText);
            Assert.Equal(0, vm.Sends);
            vm.NewCommentText = "Send once"; Flush(window);
            box.Focus(); window.KeyPressQwerty(Avalonia.Input.PhysicalKey.Enter, Avalonia.Input.RawInputModifiers.None);
            window.KeyReleaseQwerty(Avalonia.Input.PhysicalKey.Enter, Avalonia.Input.RawInputModifiers.None);
            Assert.Equal(1, vm.Sends);
            void Click(Button button)
            {
                var point = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
                window.MouseDown(point, Avalonia.Input.MouseButton.Left);
                window.MouseUp(point, Avalonia.Input.MouseButton.Left);
                Flush(window);
            }
            Click(attach); Click(preset);
            Assert.Equal(1, vm.Attaches); Assert.Equal(1, vm.Presets);
        }
        finally
        {
            window.Close(); Application.Current.Resources["FontPrimary"] = previousFont;
            Application.Current.Styles.Remove(style); Application.Current.Styles.Remove(semi); await theme.SetApplicationStyleAsync("Default", false);
            Environment.SetEnvironmentVariable("BMACHINE_APPDATA_ROOT", old);
            try { Directory.Delete(root, true); } catch { }
        }
    }
}
