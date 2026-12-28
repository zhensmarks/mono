using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.VisualTree;
using BMachine.UI.Controls;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.RegressionTests;

/// <summary>
/// Dashboard HOME stat widgets (EDITING/REVISION/LATE/SPREADSHEET) at compact and
/// normal window sizes:
///  - the top-right window/chevron button of every card must share one consistent
///    top/right alignment and must never crowd the label text;
///  - every card's rounded corners must stay fully visible inside the dashboard
///    card container at small short/narrow windows (no clipping by the parent).
/// </summary>
public class DashboardStatWidgetCompactTests
{
    internal static DashboardViewModel ModelForLayout() => Model();

    private static DashboardViewModel Model()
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
        return vm;
    }

    private static (Window Window, DashboardView View) Show(int width, int height, bool logOpen = false)
    {
        var model = Model();
        model.IsLogPanelOpen = logOpen;
        var view = new DashboardView { DataContext = model };
        foreach (var text in view.GetLogicalDescendants().OfType<TextBlock>())
            text.FontFamily = FontFamily.Default;
        var window = new Window { Width = width, Height = height, Content = view };
        window.Styles.Add(new StyleInclude(new Uri("avares://BMachine.UI/"))
        {
            Source = new Uri("avares://BMachine.UI/Styles/TrelloNavigation.axaml")
        });
        window.Show();
        SettingsSidebarResizeTests.Flush(window);
        return (window, view);
    }

    private static Grid Stats(DashboardView view) => view.FindControl<Grid>("Part_Stats")!;

    private static IReadOnlyList<StatWidget> Widgets(DashboardView view) =>
        Stats(view).GetVisualDescendants().OfType<StatWidget>().Where(w => w.IsVisible).ToList();

    private static Button CardButton(StatWidget widget) =>
        widget.GetVisualDescendants().OfType<Button>().First(b => b.Classes.Contains("StatBtn"));

    private static Button? ArrowButton(StatWidget widget) =>
        widget.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Classes.Contains("statWindowBtn"));

    private static Border DashboardCard(DashboardView view) =>
        Stats(view).GetVisualAncestors().OfType<Border>().First(b => b.ClipToBounds);

    private static Rect BoundsIn(Control control, Visual root) =>
        new Rect(control.TranslatePoint(default, root)!.Value, control.Bounds.Size);

    /// <summary>The four widgets must lay out the arrow button identically.</summary>
    private static void AssertArrowInsetsConsistent(IReadOnlyList<StatWidget> widgets)
    {
        Assert.Equal(4, widgets.Count);
        var insets = widgets.Select(w =>
        {
            var card = BoundsIn(CardButton(w), w);
            var arrow = BoundsIn(ArrowButton(w)!, w);
            return (top: arrow.Top - card.Top, right: card.Right - arrow.Right);
        }).ToList();
        foreach (var (top, right) in insets.Skip(1))
        {
            Assert.True(Math.Abs(top - insets[0].top) <= 0.5,
                $"arrow top inset differs across cards: {insets[0].top} vs {top}");
            Assert.True(Math.Abs(right - insets[0].right) <= 0.5,
                $"arrow right inset differs across cards: {insets[0].right} vs {right}");
        }
    }

    /// <summary>Arrow sits on the label row (vertically centred with it) and is inset
    /// from the card edge by the same padding that insets the card content.</summary>
    private static void AssertArrowAlignsWithHeader(StatWidget widget)
    {
        var card = BoundsIn(CardButton(widget), widget);
        var arrow = BoundsIn(ArrowButton(widget)!, widget);
        var label = widget.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "StatLabel");
        var labelBounds = BoundsIn(label, widget);
        Assert.True(Math.Abs((arrow.Top + arrow.Bottom) / 2 - (labelBounds.Top + labelBounds.Bottom) / 2) <= 2,
            $"arrow must be vertically centred on the label row (arrow centre {(arrow.Top + arrow.Bottom) / 2:0.#}, label centre {(labelBounds.Top + labelBounds.Bottom) / 2:0.#})");
        // Right inset must match the card's own content padding (16) so the glyph
        // lines up with the card grid instead of floating at an arbitrary offset.
        Assert.InRange(card.Right - arrow.Right, 14.5, 17.5);
    }

    /// <summary>The arrow must keep a clear gutter from the label text even for the
    /// longest label ("SPREADSHEET") on the narrowest compact card. The painted text
    /// extent is what matters: a trimmed label paints only up to its own bounds.</summary>
    private static void AssertArrowDoesNotCrowdLabel(StatWidget widget)
    {
        var label = widget.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "StatLabel");
        var arrow = BoundsIn(ArrowButton(widget)!, widget);
        var labelLeft = label.TranslatePoint(default, widget)!.Value.X;
        var paintedWidth = Math.Min(label.TextLayout?.Width ?? 0, label.Bounds.Width);
        var textRight = labelLeft + paintedWidth;
        var gap = arrow.Left - textRight;
        Assert.True(gap >= 6, $"arrow crowds label text: gap {gap:0.#}px < 6px");
    }

    /// <summary>No card may be cut by the dashboard card container: every card edge
    /// must stay inside the container with its rounded corner radius intact.</summary>
    private static void AssertCardsNotClipped(DashboardView view)
    {
        var container = BoundsIn(DashboardCard(view), view);
        foreach (var widget in Widgets(view))
        {
            var card = BoundsIn(CardButton(widget), view);
            Assert.True(card.Left >= container.Left + 2 && card.Top >= container.Top + 2,
                $"card cut at container top/left: card {card} inside {container}");
            Assert.True(card.Right <= container.Right - 2 && card.Bottom <= container.Bottom - 2,
                $"card clipped by container right/bottom: card {card} inside {container}");
        }
        // Symmetry: the grid must not hug one side (which is what shears corners).
        // (Top inset is legitimately larger: the nav band shares the container.)
        var cards = Widgets(view).Select(w => BoundsIn(CardButton(w), view)).ToList();
        var leftCard = cards.MinBy(c => c.Left);
        var rightCard = cards.MaxBy(c => c.Right);
        var leftInset = leftCard.Left - container.Left;
        var rightInset = container.Right - rightCard.Right;
        Assert.True(Math.Abs(leftInset - rightInset) <= 2,
            $"horizontal container insets asymmetric: left {leftInset:0.#} vs right {rightInset:0.#}");
        // The card must fit its own grid cell: a taller card is what makes the
        // parent clip the rounded corners on short windows.
        foreach (var widget in Widgets(view))
        {
            var card = BoundsIn(CardButton(widget), widget);
            Assert.True(card.Height <= widget.Bounds.Height + 0.5,
                $"card content ({card.Height:0.#}) overflows its cell ({widget.Bounds.Height:0.#}); corners will be cut by the parent");
        }
    }

    private static void SetWidgetLabels(IReadOnlyList<StatWidget> widgets)
    {
        var labels = new[] { "EDITING", "REVISION", "LATE", "SPREADSHEET" };
        for (var i = 0; i < widgets.Count && i < labels.Length; i++)
            widgets[i].Label = labels[i];
    }

    /// <summary>Vertical dead air between the header row and the number inside a card.</summary>
    private static (double AirAboveNumber, double AirBelowUnit, double NumberFont) VerticalAir(StatWidget widget)
    {
        var host = widget.GetVisualDescendants().OfType<StatValuePanel>().First();
        var number = host.Children.OfType<TextBlock>().First();
        var unit = host.Children.OfType<TextBlock>().ElementAtOrDefault(1);
        var label = widget.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "StatLabel");
        var header = (Control)label.Parent!;
        var headerBottom = header.TranslatePoint(default, widget)!.Value.Y + header.Bounds.Height;
        var numTop = number.TranslatePoint(default, widget)!.Value.Y;
        var unitBottom = unit == null ? numTop + number.Bounds.Height
            : unit.TranslatePoint(default, widget)!.Value.Y + unit.Bounds.Height;
        return (numTop - headerBottom, widget.Bounds.Height - unitBottom, number.FontSize);
    }

    /// <summary>
    /// Compact cards must spend their vertical space on the number, not on dead air:
    /// the gap between header and number stays small, the number keeps growing with
    /// card height, and the number/unit block may not be clipped at the card bottom.
    /// The 1.5x-air cap and 0.30 number-fill floor are measured against the pre-fix
    /// geometry (400x300 baseline: airAbove 13px / numFont 36.1 on a 103px card,
    /// but 480x360 had airAbove 33px and 560x420 had 55px with the same fonts).
    /// </summary>
    [AvaloniaTheory]
    [InlineData(551, 275, true)]
    [InlineData(1200, 800, false)]
    public void HomeInsetsAndCardPaddingFollowWindowWidth(int width, int height, bool compact)
    {
        var (window, view) = Show(width, height, logOpen: compact);
        try
        {
            var header = view.FindControl<Grid>("DashboardWindowDragArea")!;
            Assert.Equal(compact ? 4 : 12, header.Margin.Bottom);
            Assert.Equal(compact ? 4 : 8, Stats(view).Margin.Bottom);
            Assert.Equal(compact ? 4 : 8, Stats(view).RowSpacing);
            var widgets = Widgets(view);
            Assert.Equal(4, widgets.Count);
            Assert.All(widgets, widget => Assert.Equal(new Thickness(16, compact ? 8 : 16), CardButton(widget).Padding));
            if (!compact) return;

            var values = new[] { "6", "14", "6", "396" };
            for (int i = 0; i < widgets.Count; i++) widgets[i].Value = values[i];
            SettingsSidebarResizeTests.Flush(window);
            AssertCardsNotClipped(view);
            var compactFonts = widgets.Select(widget => VerticalAir(widget).NumberFont).ToArray();

            // Reproduce the old vertical spacing at the same width, height and LOG split.
            header.Margin = new Thickness(12);
            Stats(view).Margin = new Thickness(8, 0, 8, 8);
            Stats(view).RowSpacing = 8;
            foreach (var widget in widgets) CardButton(widget).Padding = new Thickness(16);
            SettingsSidebarResizeTests.Flush(window);
            for (int i = 0; i < widgets.Count; i++)
            {
                var previousFont = VerticalAir(widgets[i]).NumberFont;
                Assert.True(compactFonts[i] > previousFont,
                    $"{values[i]} should grow: {previousFont:0.#} to {compactFonts[i]:0.#} DIP");
            }
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(400, 300)]
    [InlineData(480, 360)]
    [InlineData(560, 420)]
    [InlineData(800, 340)]
    public void CompactCardsSpendVerticalAirOnTheNumber(int width, int height)
    {
        var (window, view) = Show(width, height);
        try
        {
            var widgets = Widgets(view);
            Assert.Equal(4, widgets.Count);
            var values = new[] { "10", "14", "2", "213" };
            for (var i = 0; i < widgets.Count; i++)
            {
                widgets[i].Value = values[i];
                widgets[i].Suffix = i == 3 ? "POIN" : "CARD";
            }
            SettingsSidebarResizeTests.Flush(window);
            foreach (var widget in widgets)
            {
                var (airAbove, airBelow, numFont) = VerticalAir(widget);
                var number = widget.FindControl<TextBlock>("PART_BarValue")!;
                var unit = widget.FindControl<TextBlock>("PART_BarSuffix")!;
                Assert.Equal(widget.Value, number.Text);
                Assert.Equal(widget.Suffix, unit.Text);
                Assert.True(number.TextLayout.Width <= number.Bounds.Width + 1);
                Assert.True(unit.TextLayout.Width <= unit.Bounds.Width + 1);
                Assert.True(unit.TranslatePoint(default, widget)!.Value.X + unit.Bounds.Width <= widget.Bounds.Width - 15);
                Assert.True(airAbove <= widget.Bounds.Height * 0.18,
                    $"dead air above number too tall: {airAbove:0.#}px on a {widget.Bounds.Height:0.#}px card");
                Assert.True(numFont >= widget.Bounds.Height * 0.30,
                    $"number too small for the card: font {numFont:0.#} on a {widget.Bounds.Height:0.#}px card");
                Assert.True(numFont > 0 && airBelow >= 2,
                    $"number/unit block clipped at card bottom (air below {airBelow:0.#}px)");
            }
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Normal-size cards keep their desktop proportions: the number fills a
    /// taller share of the card than in compact mode and the layout is unchanged.</summary>
    [AvaloniaFact]
    public void NormalSizeCardsKeepDesktopProportions()
    {
        var (window, view) = Show(1200, 800);
        try
        {
            var widgets = Widgets(view);
            Assert.Equal(4, widgets.Count);
            SettingsSidebarResizeTests.Flush(window);
            foreach (var widget in widgets)
            {
                var (airAbove, airBelow, numFont) = VerticalAir(widget);
                Assert.InRange(numFont / widget.Bounds.Height, 0.18, 0.24);
                Assert.True(airBelow >= 2, $"number/unit clipped at bottom ({airBelow:0.#}px)");
            }
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(400, 300)]
    [InlineData(480, 360)]
    [InlineData(560, 420)]
    [InlineData(800, 340)]
    [InlineData(1200, 800)]
    public void StatCardsKeepConsistentArrowAlignmentAndVisibleCorners(int width, int height)
    {
        var (window, view) = Show(width, height);
        try
        {
            var widgets = Widgets(view);
            Assert.Equal(4, widgets.Count);
            SetWidgetLabels(widgets);
            SettingsSidebarResizeTests.Flush(window);
            SettingsSidebarResizeTests.Flush(window);

            AssertCardsNotClipped(view);
            AssertArrowInsetsConsistent(widgets);
            foreach (var widget in widgets)
            {
                AssertArrowAlignsWithHeader(widget);
                AssertArrowDoesNotCrowdLabel(widget);
            }
        }
        finally
        {
            window.Close();
        }
    }
}
