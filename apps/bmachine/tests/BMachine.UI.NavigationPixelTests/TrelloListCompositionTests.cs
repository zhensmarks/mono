using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BMachine.UI.Controls;
using BMachine.UI.Models;
using BMachine.UI.RegressionTests;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.NavigationPixelTests;

public class TrelloListCompositionTests
{
    public static IEnumerable<object[]> Matrix => from style in new[] { "Sakuga", "Default", "Ink" }
        from light in new[] { false, true } from embedded in new[] { false, true }
        select new object[] { style, light, embedded };

    [AvaloniaTheory, MemberData(nameof(Matrix))]
    public async Task PopulatedProductionHasOneListBelowHeaderAndStatusNeverTemplatesCards(string style, bool light, bool embedded)
    {
        var app = Application.Current!;
        // The Skia harness has a dark-only dictionary; match production's actual palette
        // rather than only setting RequestedThemeVariant and mislabelling dark captures.
        var darkPalette = app.Resources.MergedDictionaries.OfType<ResourceInclude>()
            .First(x => x.Source?.ToString() == "avares://BMachine.UI/Themes/DarkTheme.axaml");
        int paletteIndex = app.Resources.MergedDictionaries.IndexOf(darkPalette);
        var palette = new ResourceInclude(new Uri("avares://BMachine.UI/"))
            { Source = new Uri($"avares://BMachine.UI/Themes/{(light ? "Light" : "Dark")}Theme.axaml") };
        app.Resources.MergedDictionaries[paletteIndex] = palette;
        // Match App.axaml: unresolved explicit templates otherwise hide this bug in headless fixtures.
        var locator = new BMachine.UI.ViewLocator();
        app.DataTemplates.Add(locator);
        var db = new FakeDatabase();
        var theme = await TestLicensedSakuga.CreateThemeAsync(db);
        var fluent = app.Styles.OfType<FluentTheme>().ToArray();
        foreach (var item in fluent) app.Styles.Remove(item);
        var semi = Include("avares://Semi.Avalonia/Themes/Index.axaml");
        var navigation = Include("avares://BMachine.UI/Styles/TrelloNavigation.axaml");
        var faces = Include("avares://BMachine.UI/Styles/SakugaControls.axaml");
        app.Styles.Insert(0, semi); app.Styles.Add(navigation); app.Styles.Add(faces);
        var oldFont = app.Resources["FontPrimary"];
        app.Resources["FontPrimary"] = new FontFamily("avares://BMachine.UI/Assets/Fonts#Inter");
        app.Resources["BoolToColorConverter"] = new BMachine.UI.Converters.BoolToColorConverter();
        app.Resources["SakugaReducedMotion"] = true;
        theme.SetTheme(light ? BMachine.SDK.ThemeVariantType.Light : BMachine.SDK.ThemeVariantType.Dark);
        await theme.SetApplicationStyleAsync(style, false);
        var vm = new UnifiedTrelloViewModel(db, new EditingCardListViewModel(db), new RevisionCardListViewModel(db), new LateCardListViewModel(db)) { IsEmbedded = embedded };
        foreach (var field in new[] { "_editingAutoRefreshStarted", "_revisionAutoRefreshStarted", "_lateAutoRefreshStarted" })
            typeof(UnifiedTrelloViewModel).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(vm, true);
        foreach (var list in new BaseTrelloListViewModel[] { vm.EditingVM, vm.RevisionVM, vm.LateVM })
        {
            list.StatusMessage = "Synthetic offline fixture — no API";
            for (int i = 0; i < 5; i++) list.Cards.Add(new TrelloCard { Id = "synthetic-" + i, Name = "29658801_ SDK HOLLY KIDS_SHANTY " + i, Pos = 1000 * (i + 1) });
        }
        var view = new UnifiedTrelloView { DataContext = vm };
        var window = new Window { Content = view, Width = 463, Height = 623 };
        var evidence = Environment.GetEnvironmentVariable("BMACHINE_TRELLO_LAYOUT_EVIDENCE")!;
        Directory.CreateDirectory(evidence);
        try
        {
            window.Show(); Flush(window);
            for (int tab = 0; tab < 3; tab++)
            {
                var rail = view.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("outlinedNavigation"));
                var headers = rail.GetVisualDescendants().OfType<RadioButton>().ToArray();
                Assert.Equal(3, headers.Length);
                Assert.Same(new[] { vm.SwitchToEditingCommand, vm.SwitchToRevisionCommand, vm.SwitchToLateCommand }[tab], headers[tab].Command);
                Assert.True(headers[tab].Focus(NavigationMethod.Tab));
                window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
                window.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None);
                Flush(window);
                Assert.Equal(tab, vm.SelectedTab);
                Assert.True(headers[tab].IsChecked);
                window.FocusManager!.ClearFocus(); Flush(window);
                foreach (var width in new[] { 463, 950, 360, 463 })
                {
                    window.Width = width; Flush(window);
                    string id = $"{style}-{(light ? "light" : "dark")}-{(embedded ? "embedded" : "standalone")}-tab{tab}-{width}";
                    using (var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1)))
                    { bitmap.Render(window); bitmap.Save(Path.Combine(evidence, id + ".png")); }
                    var lists = view.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible && c is EditingCardListView or RevisionCardListView or LateCardListView).ToArray();
                    Assert.True(lists.Length == 1, $"{id}: expected one native list, found {lists.Length}; status must not fall back to global card-list templates.");
                    if (style == "Sakuga" && width == 360) TabRailPixels.CheckOutlined(window, rail, headers[tab], headers);
                    Assert.False(SakugaTabChrome.GetEnabled(rail));
                    Assert.DoesNotContain(rail.GetVisualDescendants(), c => c is ListBoxItem or EditingCardListView or RevisionCardListView or LateCardListView);
                    var railRect = new Rect(rail.TranslatePoint(default, window)!.Value, rail.Bounds.Size);
                    var listRect = new Rect(lists[0].TranslatePoint(default, window)!.Value, lists[0].Bounds.Size);
                    Assert.True(railRect.Top < 100, $"{id}: header displaced to {railRect}");
                    Assert.True(listRect.Top >= railRect.Bottom, $"{id}: list {listRect} must start below header {railRect}");
                    Assert.True(listRect.Height > 250, $"{id}: status must not reserve card-list height: {listRect}");
                    Assert.Equal(5, view.GetVisualDescendants().OfType<Border>().Count(c => c.IsEffectivelyVisible && c.Name == "CardContainer"));
                    File.WriteAllText(Path.Combine(evidence, id + ".json"), System.Text.Json.JsonSerializer.Serialize(new { style, light, embedded, tab, width, lists = lists.Length, rail = railRect.ToString(), list = listRect.ToString() }));
                }
            }
        }
        finally
        {
            window.Close(); app.DataTemplates.Remove(locator); app.Styles.Remove(faces); app.Styles.Remove(navigation); app.Styles.Remove(semi);
            foreach (var item in fluent) app.Styles.Insert(0, item);
            app.Resources["FontPrimary"] = oldFont; app.Resources["SakugaReducedMotion"] = false;
            await theme.SetApplicationStyleAsync("Default", false);
            app.Resources.MergedDictionaries[paletteIndex] = darkPalette;
        }
    }
    private static StyleInclude Include(string uri) => new(new Uri("avares://BMachine.UI/")) { Source = new Uri(uri) };
    private static void Flush(Window window) { Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); Dispatcher.UIThread.RunJobs(); }
}
