using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BMachine.UI.Models;
using BMachine.UI.RegressionTests;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.AvatarPixelTests;

// Deliberately uses only the pre-existing public API so the identical compiled fixture
// can render the preserved pre-change UI assembly in a separate scratch test output.
public class TrelloRefreshComparisonTests
{
    public static IEnumerable<object[]> Matrix => from tab in new[] { 0, 1, 2 } from dark in new[] { false, true } from embedded in new[] { false, true } select new object[] { tab, dark, embedded };
    [AvaloniaTheory, MemberData(nameof(Matrix))]
    public async Task MatchedPopulatedRefreshStates(int tab, bool dark, bool embedded)
    {
        var db = new FakeDatabase(); var theme = await TestLicensedSakuga.CreateThemeAsync(db);
        await theme.SetApplicationStyleAsync("Sakuga", false);
        theme.SetTheme(dark ? BMachine.SDK.ThemeVariantType.Dark : BMachine.SDK.ThemeVariantType.Light);
        var app = Application.Current!;
        app.Resources["SakugaMotion"] = "Full"; app.Resources["SakugaReducedMotion"] = false;
        var oldFont = app.Resources["FontPrimary"]; app.Resources["FontPrimary"] = new FontFamily("avares://BMachine.UI/Assets/Fonts#Inter");
        bool converter = !app.Resources.ContainsKey("BoolToColorConverter");
        if (converter) app.Resources["BoolToColorConverter"] = new BMachine.UI.Converters.BoolToColorConverter();
        var vm = new UnifiedTrelloViewModel(db, new EditingCardListViewModel(db), new RevisionCardListViewModel(db), new LateCardListViewModel(db)) { IsEmbedded = embedded };
        foreach (var field in new[] { "_editingAutoRefreshStarted", "_revisionAutoRefreshStarted", "_lateAutoRefreshStarted" })
            typeof(UnifiedTrelloViewModel).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(vm, true);
        vm.SelectedTab = tab; var active = vm.ActiveViewModel;
        active.IsOnline = true; active.StatusMessage = "Synthetic fixture ready";
        for (int i = 0; i < 5; i++) active.Cards.Add(new TrelloCard { Id = $"synthetic-{i}", Name = $"Synthetic production card {i}" });
        var fluent = app.Styles.OfType<FluentTheme>().ToArray(); foreach (var style in fluent) app.Styles.Remove(style);
        var semi = new StyleInclude(new Uri("avares://BMachine.UI/")) { Source = new Uri("avares://Semi.Avalonia/Themes/Index.axaml") };
        var faces = new StyleInclude(new Uri("avares://BMachine.UI/")) { Source = new Uri("avares://BMachine.UI/Styles/SakugaControls.axaml") };
        app.Styles.Insert(0, semi); app.Styles.Add(faces);
        var locator = new BMachine.UI.ViewLocator(); app.DataTemplates.Add(locator);
        var view = new UnifiedTrelloView { DataContext = vm };
        var w = new Window { Width = 720, Height = 480, Content = view };
        void Flush() { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); Dispatcher.UIThread.RunJobs(); }
        void Shot(string state)
        {
            Flush(); Assert.Single(view.GetVisualDescendants().Where(c => c is EditingCardListView or RevisionCardListView or LateCardListView));
            Assert.Equal(5, view.GetVisualDescendants().OfType<TextBlock>().Count(c => c.Text?.StartsWith("Synthetic production card ") == true && c.IsEffectivelyVisible));
            var dir = Environment.GetEnvironmentVariable("BMACHINE_REFRESH_COMPARE_EVIDENCE"); if (string.IsNullOrEmpty(dir)) return;
            Directory.CreateDirectory(dir);
            using var image = new RenderTargetBitmap(PixelSize.FromSize(w.ClientSize, 1)); image.Render(w);
            image.Save(Path.Combine(dir, $"{tab}-{(embedded ? "embedded" : "standalone")}-{(dark ? "dark" : "light")}-{state}.png"));
        }
        try
        {
            w.Show(); Flush(); Shot("idle");
            active.IsRefreshing = true; active.StatusMessage = "Refreshing synthetic list…"; Flush(); Shot("busy");
            w.Width = 360; Flush(); Shot("busy-narrow");
            active.IsRefreshing = false; active.StatusMessage = "Synthetic fixture ready";
        }
        finally
        {
            w.Close(); app.DataTemplates.Remove(locator); app.Styles.Remove(faces); app.Styles.Remove(semi);
            foreach (var style in fluent) app.Styles.Insert(0, style);
            app.Resources["FontPrimary"] = oldFont; if (converter) app.Resources.Remove("BoolToColorConverter");
            await theme.SetApplicationStyleAsync("Default", false);
        }
    }
}
