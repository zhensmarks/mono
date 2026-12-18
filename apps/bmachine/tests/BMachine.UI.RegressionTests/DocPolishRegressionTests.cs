using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.RegressionTests;

public sealed class DocPolishRegressionTests
{
    private static DashboardViewModel Model(bool floating)
    {
        var vm = (DashboardViewModel)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(DashboardViewModel));
        vm.BatchVM = new BatchViewModel(null, null) { IsDocFloating = floating };
        return vm;
    }
    private static void Layout(Window window) { window.UpdateLayout(); Dispatcher.UIThread.RunJobs(); }
    private static void Fonts(Control view)
    {
        foreach (var text in view.GetLogicalDescendants().OfType<TextBlock>()) text.FontFamily = Avalonia.Media.FontFamily.Default;
    }

    [AvaloniaTheory]
    [InlineData(false, 220, 1)] [InlineData(false, 320, 3)]
    [InlineData(true, 220, 1)] [InlineData(true, 460, 3)]
    public void FittingChipsAreCentered(bool floating, double width, int count)
    {
        var view = new DocPanelView { DataContext = Model(floating) };
        var strip = view.FindControl<ScrollViewer>("TabStripScroll")!;
        var items = strip.GetLogicalDescendants().OfType<ItemsControl>().Single();
        items.ItemTemplate = null;
        items.ItemsSource = Enumerable.Range(1, count).Select(_ => new Border { Width = 24, Height = 24 }).ToArray();
        var window = new Window { Width = width, Height = 430, Content = view };
        try
        {
            Fonts(view); window.Show(); Layout(window);
            var content = Assert.IsType<StackPanel>(strip.Content);
            var point = content.TranslatePoint(default, strip)!.Value;
            Assert.True(point.X > 0);
            Assert.InRange(Math.Abs(point.X + content.Bounds.Width / 2 - strip.Bounds.Width / 2), 0, 1);
            Assert.Equal(0, strip.Offset.X);
            items.ItemsSource = Enumerable.Range(1, 40).Select(_ => new Border { Width = 24, Height = 24 }).ToArray();
            Layout(window);
            Assert.True(strip.Extent.Width > strip.Viewport.Width);
            var first = items.GetVisualDescendants().OfType<Border>().First(b => b.Width == 24);
            Assert.InRange(first.TranslatePoint(default, strip)!.Value.X, 0, 1);
            strip.Offset = new Vector(strip.Extent.Width, 0); Layout(window);
            var add = strip.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("docAddChip"));
            var x = add.TranslatePoint(default, strip)!.Value.X;
            Assert.True(x >= 0 && x + add.Bounds.Width <= strip.Viewport.Width + 1);
            items.ItemsSource = new[] { new Border { Width = 24, Height = 24 } }; Layout(window);
            Assert.Equal(0, strip.Offset.X);
            Assert.InRange(Math.Abs(content.TranslatePoint(default, strip)!.Value.X + content.Bounds.Width / 2 - strip.Bounds.Width / 2), 0, 1);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void DockedToolbarHasNoRedundantDetachButton()
    {
        var vm = Model(false);
        var view = new DocPanelView { DataContext = vm };
        Assert.DoesNotContain(view.GetLogicalDescendants().OfType<Button>(), b => ReferenceEquals(b.Command, vm.BatchVM.ToggleDocFloatingCommand));
    }

    [AvaloniaTheory]
    [InlineData(220, "NavXs")] [InlineData(320, "NavSm")] [InlineData(460, "NavMd")]
    public void FloatingHeaderActionsStayInsideAndTrashGlyphIsCentered(double width, string density)
    {
        var window = new DocFloatingWindow { Width = width, Height = 430, DataContext = Model(true) };
        window.Styles.Add(new Avalonia.Markup.Xaml.Styling.StyleInclude(new Uri("avares://BMachine.UI/"))
        {
            Source = new Uri("avares://BMachine.UI/Styles/TrelloNavigation.axaml")
        });
        window.Classes.Add(density);
        try
        {
            Fonts(window); window.Show(); Layout(window);
            var buttons = window.GetLogicalDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && !b.GetVisualAncestors().OfType<DocPanelView>().Any()).ToArray();
            var trash = buttons.Single(b => b.Content is PathIcon icon && icon.Data == window.FindResource("IconTrash"));
            Assert.Contains("docTool", trash.Classes);
            Assert.Equal(new Thickness(6), trash.Padding);
            var glyph = Assert.IsType<PathIcon>(trash.Content);
            var p = glyph.TranslatePoint(default, trash)!.Value;
            Assert.InRange(Math.Abs(p.X + glyph.Bounds.Width / 2 - trash.Bounds.Width / 2), 0, 1);
            Assert.InRange(Math.Abs(p.Y + glyph.Bounds.Height / 2 - trash.Bounds.Height / 2), 0, 1);
            var headerButtons = buttons.Where(b => b.GetVisualAncestors().OfType<DocPanelView>().Any() == false).ToArray();
            foreach (var button in headerButtons)
            {
                var pos = button.TranslatePoint(default, window)!.Value;
                Assert.True(pos.X >= 0 && pos.X + button.Bounds.Width <= window.Bounds.Width);
            }
            for (var i = 1; i < headerButtons.Length; i++)
            {
                var left = headerButtons[i - 1].TranslatePoint(default, window)!.Value;
                var right = headerButtons[i].TranslatePoint(default, window)!.Value;
                Assert.True(right.X >= left.X + headerButtons[i - 1].Bounds.Width + 4);
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void ClosingFloatingDocReturnsToDockWithoutChangingTabOrText()
    {
        var vm = Model(false);
        vm.BatchVM.SelectedActivityMode = 3;
        vm.BatchVM.SchoolName = "School kept across detach";
        vm.BatchVM.SchoolAddress = "Address kept across detach";
        var tab = vm.BatchVM.ActiveDocTab;
        vm.BatchVM.ToggleDocFloatingCommand.Execute(null);
        Assert.True(vm.BatchVM.IsDocFloating);
        var first = new DocFloatingWindow { DataContext = vm };
        Fonts(first); first.Show(); Layout(first); first.Close();
        Assert.False(vm.BatchVM.IsDocFloating);
        Assert.Equal(3, vm.BatchVM.SelectedActivityMode);
        Assert.Same(tab, vm.BatchVM.ActiveDocTab);
        Assert.Equal("School kept across detach", vm.BatchVM.SchoolName);
        Assert.Equal("Address kept across detach", vm.BatchVM.SchoolAddress);
        vm.BatchVM.ToggleDocFloatingCommand.Execute(null);
        var second = new DocFloatingWindow { DataContext = vm };
        try
        {
            Fonts(second); second.Show(); Layout(second);
            var close = second.GetLogicalDescendants().OfType<Button>().Single(b => Equals(b.Content, "Close"));
            close.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.False(vm.BatchVM.IsDocFloating);
            Assert.Equal(3, vm.BatchVM.SelectedActivityMode);
            Assert.Same(tab, vm.BatchVM.ActiveDocTab);
        }
        finally { second.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false, false)] [InlineData(true, false)] [InlineData(true, true)]
    public void AddressFieldMatchesNameFieldHeight(bool floating, bool second)
    {
        var vm = Model(floating); vm.BatchVM.IsSecondLogoVisible = second;
        vm.BatchVM.SchoolAddress = "JL. LOBI-LOBI NO. 12, PASAR MINGGU, JAKARTA SELATAN 12540";
        var view = new DocPanelView { DataContext = vm };
        var window = new Window { Width = 220, Height = 430, Content = view };
        try
        {
            Fonts(view); window.Show(); Layout(window);
            var boxes = view.GetVisualDescendants().OfType<TextBox>().Where(b => b.IsEffectivelyVisible).ToArray();
            var address = boxes.Single(b => b.Watermark == "Alamat Lengkap");
            var name = boxes.Single(b => b.Watermark != null && b.Watermark.StartsWith("Nama"));

            Assert.Equal(name.Bounds.Height, address.Bounds.Height, 1);
            Assert.Equal(Avalonia.Media.TextWrapping.NoWrap, address.TextWrapping);
            Assert.False(address.AcceptsReturn);

            var scroll = address.GetVisualDescendants().OfType<ScrollViewer>().First();
            Assert.True(scroll.Extent.Width > scroll.Viewport.Width, "alamat panjang harus menggulir horizontal, bukan meninggikan kotak");
        }
        finally { window.Close(); }
    }
}