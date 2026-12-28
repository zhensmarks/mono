using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.VisualTree;
using BMachine.UI.Controls;
using BMachine.UI.ViewModels;
using Xunit;
using Xunit.Abstractions;

namespace BMachine.UI.RegressionTests;

/// <summary>Temporary diagnostic dump of dashboard stat-card vertical geometry (compact vs normal).</summary>
public class DashboardStatVerticalDumpTests
{
    private readonly ITestOutputHelper _out;
    public DashboardStatVerticalDumpTests(ITestOutputHelper output) => _out = output;

    [AvaloniaTheory]
    [InlineData(400, 300)]
    [InlineData(480, 360)]
    [InlineData(560, 420)]
    [InlineData(800, 340)]
    [InlineData(1200, 800)]
    public void DumpVerticalGeometry(int width, int height)
    {
        var vm = (DashboardViewModel)System.Runtime.CompilerServices.RuntimeHelpers
            .GetUninitializedObject(typeof(DashboardViewModel));
        vm.LogItems = new();
        vm.BatchVM = new BatchViewModel(null, null);
        vm.IsBatchVisible = true;
        vm.IsFolderLockerVisible = true;
        vm.UserName = "Verification Profile";
        vm.Greeting = "Good evening";
        vm.IsOnline = true;
        vm.StatEditing = "10";
        vm.StatRevision = "14";
        vm.StatLate = "2";
        vm.StatPoints = "213";

        var view = new BMachine.UI.Views.DashboardView { DataContext = vm };
        foreach (var text in view.GetLogicalDescendants().OfType<TextBlock>())
            text.FontFamily = FontFamily.Default;
        var window = new Window { Width = width, Height = height, Content = view };
        window.Styles.Add(new Avalonia.Markup.Xaml.Styling.StyleInclude(new Uri("avares://BMachine.UI/"))
        {
            Source = new Uri("avares://BMachine.UI/Styles/TrelloNavigation.axaml")
        });
        window.Show();
        SettingsSidebarResizeTests.Flush(window);
        try
        {
            var stats = view.FindControl<Grid>("Part_Stats")!;
            var widgets = stats.GetVisualDescendants().OfType<StatWidget>().Where(w => w.IsVisible).ToList();
            _out.WriteLine($"window {width}x{height}");
            foreach (var w in widgets)
            {
                var host = w.GetVisualDescendants().OfType<StatValuePanel>().FirstOrDefault();
                var number = host?.Children.OfType<TextBlock>().FirstOrDefault();
                var unit = host?.Children.OfType<TextBlock>().ElementAtOrDefault(1);
                var header = w.GetVisualDescendants().FirstOrDefault(c => c.Name == "StatLabel")?.Parent as Control;
                double Top(Control? c) => c == null ? -1 : c.TranslatePoint(default, w)!.Value.Y;
                double Bottom(Control? c) => c == null ? -1 : Top(c) + c.Bounds.Height;
                _out.WriteLine($"  widgetH={w.Bounds.Height:0.#} | headerTop={Top(header):0.#} headerBottom={Bottom(header):0.#} | hostTop={Top(host):0.#} hostBottom={Bottom(host):0.#} numFont={number?.FontSize:0.#} numH={number?.Bounds.Height:0.#} numTop={Top(number):0.#} numBaseline={number?.TextLayout?.TextLines[0].Baseline:0.#} unitFont={unit?.FontSize:0.#} unitTop={Top(unit):0.#} unitBottom={Bottom(unit):0.#} | airAboveNum={Top(number) - Bottom(header):0.#} airBelowUnit={w.Bounds.Height - Bottom(unit):0.#}");
            }
        }
        finally { window.Close(); }
    }
}
