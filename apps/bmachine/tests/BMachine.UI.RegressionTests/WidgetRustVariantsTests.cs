using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BMachine.UI.Controls;
using BMachine.UI.ViewModels;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class WidgetRustVariantsTests
{
    private static IEnumerable<GeometryDrawing> Shapes(Drawing drawing) => drawing is GeometryDrawing shape
        ? new[] { shape } : drawing is DrawingGroup group ? group.Children.SelectMany(Shapes) : Enumerable.Empty<GeometryDrawing>();
    private static GeometryDrawing[] Render(string pattern, string surface, double width = 650, double height = 240)
    {
        var control = new WidgetDecoration { Pattern = pattern, Surface = surface, Accent = Brushes.MediumPurple, Value = "4" };
        control.Measure(new Size(width, height)); control.Arrange(new Rect(0, 0, width, height));
        var drawing = new DrawingGroup(); using (var context = drawing.Open()) control.Render(context);
        return Shapes(drawing).ToArray();
    }
    [AvaloniaTheory]
    [InlineData(650)] [InlineData(1200)]
    public void GaugeIsAWideUpperSemiellipseNotACircleAndNeedle(double width)
    {
        var shapes = Render("None", "Gauge", width);
        Assert.NotEmpty(shapes);
        var track = shapes[0].Geometry!.Bounds;
        Assert.True(track.Width > width * .9, $"Gauge track must span the widget: {track}");
        Assert.True(track.Height > 20, $"Gauge must be curved, not a flat chord: {track}");
        Assert.True(track.Height < track.Width * .4);
        Assert.All(shapes, s => Assert.Null(s.Brush));
    }
    [AvaloniaTheory]
    [InlineData("Solid")] [InlineData("Gradient")] [InlineData("Glass")]
    public void ExplicitSurfaceChoiceActuallyPaints(string surface)
        => Assert.Contains(Render("None", surface), shape => shape.Brush != null);

    [AvaloniaFact]
    public void GaugeRatiosTrackTheMaximumOfAllFourValuesLive()
    {
        var vm = (DashboardViewModel)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(DashboardViewModel));
        vm.StatEditing = "2"; vm.StatRevision = "4"; vm.StatLate = "6"; vm.StatPoints = "8";
        double Ratio(string name) => Convert.ToDouble(typeof(DashboardViewModel).GetProperty(name)?.GetValue(vm) ?? -1d);
        Assert.Equal(.25, Ratio("StatEditingGaugeRatio"));
        Assert.Equal(.5, Ratio("StatRevisionGaugeRatio"));
        Assert.Equal(.75, Ratio("StatLateGaugeRatio"));
        Assert.Equal(1, Ratio("StatPointsGaugeRatio"));
        vm.StatPoints = "16";
        Assert.Equal(.125, Ratio("StatEditingGaugeRatio"));
        Assert.Equal(.25, Ratio("StatRevisionGaugeRatio"));
        Assert.Equal(.375, Ratio("StatLateGaugeRatio"));
        vm.StatEditing = vm.StatRevision = vm.StatLate = vm.StatPoints = "0";
        Assert.Equal(0, Ratio("StatEditingGaugeRatio"));
        Assert.Equal(0, Ratio("StatPointsGaugeRatio"));
    }

    [AvaloniaTheory]
    [InlineData("Rust Doodle")] [InlineData("Dots")] [InlineData("Impulse")] [InlineData("Seigaiha")]
    public void RustMotifsAreDistinctAndNotConfinedToTheRightThird(string pattern)
    {
        var shapes = Render(pattern, "Outline");
        Assert.NotEmpty(shapes);
        Assert.Contains(shapes, shape => shape.Geometry!.Bounds.Left < 650 * .5);
    }

    [AvaloniaFact]
    public async Task SelectionPersistsAndBootstrapRestoresBeforeSettingsOpens()
    {
        var db = new FakeDatabase();
        var vm = new SettingsViewModel();
        typeof(SettingsViewModel).GetField("_database", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(vm,db);
        var widget = new StatWidget { DisplayMode = StatDisplayMode.Bar, Value = "4", GaugeRatio = .5 };
        var window = new Window { Width = 650, Height = 240, Content = widget };
        try
        {
            window.Show(); window.UpdateLayout(); Dispatcher.UIThread.RunJobs();
            vm.WidgetPattern = "Dots"; vm.WidgetSurface = "Gauge";
            window.UpdateLayout(); Dispatcher.UIThread.RunJobs();
            var decoration = Assert.Single(widget.GetVisualDescendants().OfType<WidgetDecoration>());
            Assert.Equal("Dots",decoration.Pattern); Assert.Equal("Gauge",decoration.Surface);
            Assert.Equal(.5,decoration.GaugeRatio);
            Assert.Equal("Dots",await db.GetAsync<string>("Settings.Widget.Pattern"));
            Assert.Equal("Gauge",await db.GetAsync<string>("Settings.Widget.Surface"));
            var method = typeof(BMachine.UI.Services.SettingsPreloadService).GetMethod("LoadWidgetAppearanceAsync");
            Assert.NotNull(method);
            Application.Current!.Resources["WidgetPattern"] = "None";
            Application.Current.Resources["WidgetSurface"] = "Outline";
            await (Task)method!.Invoke(new BMachine.UI.Services.SettingsPreloadService(db),null)!;
            window.UpdateLayout(); Dispatcher.UIThread.RunJobs();
            Assert.Equal("Dots",decoration.Pattern); Assert.Equal("Gauge",decoration.Surface);
        }
        finally { window.Close(); Application.Current!.Resources["WidgetPattern"] = "Doodle"; Application.Current.Resources["WidgetSurface"] = "Outline"; }
    }

    [AvaloniaFact]
    public void GaugeSelectionCentersAndScalesTheNativeValue()
    {
        var widget = new StatWidget { DisplayMode = StatDisplayMode.Bar, Value = "16", Suffix = "POIN" };
        var window = new Window { Width = 650, Height = 240, Content = widget };
        try
        {
            window.Show(); window.UpdateLayout(); Dispatcher.UIThread.RunJobs();
            var value = widget.FindControl<TextBlock>("PART_BarValue")!;
            var size = value.FontSize;
            Application.Current!.Resources["WidgetSurface"] = "Gauge";
            window.UpdateLayout(); Dispatcher.UIThread.RunJobs();
            Assert.True(value.FontSize < size);
            var host = Assert.Single(widget.GetVisualDescendants().OfType<StatValuePanel>());
            Assert.True(host.CenterValue);
            Assert.True(host.IsVisible);
            var unit = widget.FindControl<TextBlock>("PART_BarSuffix")!;
            var numberOrigin = value.TranslatePoint(default, host)!.Value;
            var unitOrigin = unit.TranslatePoint(default, host)!.Value;
            Assert.InRange(numberOrigin.X - (host.Bounds.Width - (unitOrigin.X + unit.Bounds.Width)), -1, 1);
            Assert.InRange(unitOrigin.X - numberOrigin.X - value.Bounds.Width, 4, 8);
        }
        finally { window.Close(); Application.Current!.Resources["WidgetSurface"] = "Outline"; }
    }

    [AvaloniaFact]
    public async Task SqliteReopenRestoresNoneAndGaugeWithoutWritingAProfile()
    {
        var dir = Path.Combine(Environment.GetEnvironmentVariable("TMPDIR") ?? Path.GetTempPath(), "widget-variants-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir,"settings.db");
            var first = new BMachine.Core.Database.DatabaseService(path);
            await first.SetAsync("Settings.Widget.Pattern","None");
            await first.SetAsync("Settings.Widget.Surface","Gauge");
            var reopened = new BMachine.Core.Database.DatabaseService(path);
            await new BMachine.UI.Services.SettingsPreloadService(reopened).LoadWidgetAppearanceAsync();
            Assert.Equal("None",Application.Current!.Resources["WidgetPattern"]);
            Assert.Equal("Gauge",Application.Current.Resources["WidgetSurface"]);
            Assert.Empty(Render("None","Outline"));
            Assert.Single(Render("None","Gauge")); // zero ratio only has the track
        }
        finally
        {
            Application.Current!.Resources["WidgetPattern"] = "Doodle";
            Application.Current.Resources["WidgetSurface"] = "Outline";
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(dir,true);
        }
    }

    [AvaloniaTheory]
    [InlineData(.25)] [InlineData(.5)] [InlineData(.75)] [InlineData(1)]
    public void PartialGaugeEndsAtTheRustRatio(double ratio)
    {
        var control = new WidgetDecoration { Surface = "Gauge", GaugeRatio = ratio };
        control.Measure(new Size(650,240)); control.Arrange(new Rect(0,0,650,240));
        var drawing = new DrawingGroup(); using (var context = drawing.Open()) control.Render(context);
        var shapes = Shapes(drawing).ToArray(); Assert.Equal(2,shapes.Length);
        Assert.Equal(325 - 321 * Math.Cos(Math.PI * ratio),shapes[1].Geometry!.Bounds.Right,5);
        Assert.True(shapes[1].Geometry.Bounds.Height > 0);
    }

    [AvaloniaFact]
    public void MissingSurfaceDefaultsToOutline()
    {
        Assert.Equal("Outline", new SettingsViewModel().WidgetSurface);
        Assert.Equal("Outline", new WidgetDecoration().Surface);
    }
}
