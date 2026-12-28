using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using BMachine.UI.Controls;
using BMachine.UI.Models;
using BMachine.UI.RegressionTests;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using CommunityToolkit.Mvvm.Input;
using Xunit;

namespace BMachine.UI.CompactPixelTests;

[CollectionDefinition("BeamComposer", DisableParallelization = true)]
public class BeamComposerCollection { }

[Collection("BeamComposer")]
public class BeamLaunchComposerTests
{
    sealed record Actions(RelayCommand Command);
    static void Flush(Window w) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); Dispatcher.UIThread.RunJobs(); }
    static SakugaFxHost? Fx(Control c) => AdornerLayer.GetAdornerLayer(c)?.Children.OfType<SakugaFxHost>().SingleOrDefault();

    [AvaloniaTheory]
    [InlineData("Sakuga", false, true, true)]
    [InlineData("Sakuga", false, true, false)]
    [InlineData("Sakuga", true, true, true)]
    [InlineData("SakugaOff", false, true, true)]
    [InlineData("Sakuga", false, false, true)]
    [InlineData("Default", false, true, true)]
    [InlineData("Ink", false, true, true)]
    public async Task BeamIsSubmissionIntentNotSuccessAndNeverConsumesTheDraft(string appStyle, bool reduced, bool enabled, bool keyboard)
    {
        var previous = Environment.GetEnvironmentVariable("BMACHINE_APPDATA_ROOT");
        var root = Path.Combine(Path.GetTempPath(), "beam-intent-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root); Environment.SetEnvironmentVariable("BMACHINE_APPDATA_ROOT", root);
        var theme = await TestLicensedSakuga.CreateThemeAsync();
        await theme.SetApplicationStyleAsync(appStyle == "SakugaOff" ? "Sakuga" : appStyle, false);
        Application.Current!.Resources["SakugaMotion"] = appStyle == "SakugaOff" ? "Off" : "Full";
        Application.Current.Resources["SakugaReducedMotion"] = reduced;
        var style = new StyleInclude(new Uri("avares://BMachine.UI/")) { Source = new Uri("avares://BMachine.UI/Styles/SakugaControls.axaml") };
        Application.Current.Styles.Add(style);
        // No Trello client: the compiled production window uses an inert command spy.
        var vm = new EditingCardListViewModel(new FakeDatabase()) { SelectedCard = new TrelloCard { Id = "synthetic" }, NewCommentText = "Retain on pending/failure" };
        var w = new CommentWindow { DataContext = vm, Width = 320, Height = 540 };
        var button = w.FindControl<TrelloLaunchButton>("Part_LaunchComment")!;
        int calls = 0;
        var actions = new Actions(new RelayCommand(() =>
        {
            // The effect must exist BEFORE a backend command even begins.
            calls++;
            Assert.Equal(appStyle == "Sakuga" && !reduced ? "doon" : null, Fx(button)?.LastWord);
        }, () => enabled));
        using var binding = button.Bind(Button.CommandProperty, new Binding("Command") { Source = actions });
        try
        {
            w.Show(); Flush(w);
            var box = w.FindControl<TextBox>("Part_CommentTextBox")!;
            if (keyboard)
            {
                box.Focus(); w.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None); w.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            }
            else
            {
                var p = button.TranslatePoint(new Point(18,18), w)!.Value;
                w.MouseDown(p, MouseButton.Left); w.MouseUp(p, MouseButton.Left);
            }
            Flush(w);
            Assert.Equal(enabled ? 1 : 0, calls);
            Assert.Equal("Retain on pending/failure", vm.NewCommentText);
            if (!enabled) Assert.Null(Fx(button));
            await Task.Delay(160); Flush(w);
            if (Environment.GetEnvironmentVariable("BMACHINE_VIEW_EVIDENCE") is {} dir)
            {
                Directory.CreateDirectory(dir);
                using var bmp = new RenderTargetBitmap(new PixelSize(320,540)); bmp.Render(w);
                bmp.Save(Path.Combine(dir,$"beam-intent-{appStyle}-{reduced}-{enabled}-{keyboard}.png"));
            }
            await Task.Delay(500); Flush(w); Fx(button)?.TickForTest();
            Assert.False(Fx(button)?.IsScheduled ?? false);
            Assert.Equal("Retain on pending/failure",vm.NewCommentText);
        }
        finally
        {
            w.Close(); Application.Current.Styles.Remove(style); Application.Current.Resources["SakugaReducedMotion"] = false;
            Application.Current.Resources["SakugaMotion"] = "Full";
            await theme.SetApplicationStyleAsync("Default",false);
            Environment.SetEnvironmentVariable("BMACHINE_APPDATA_ROOT",previous);
            try { Directory.Delete(root,true); } catch { }
        }
    }
}
