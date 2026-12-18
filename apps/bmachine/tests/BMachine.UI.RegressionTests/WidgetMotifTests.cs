using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.VisualTree;
using BMachine.UI.Controls;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class WidgetMotifTests
{
    private static DrawingGroup Render(string pattern, double width = 240, double height = 140, string surface = "Outline", string value = "0")
    {
        var control = new WidgetDecoration { Pattern = pattern, Surface = surface, Value = value, Accent = Brushes.MediumPurple };
        control.Measure(new Size(width, height));
        control.Arrange(new Rect(0, 0, width, height));
        var drawing = new DrawingGroup();
        using (var context = drawing.Open()) control.Render(context);
        return drawing;
    }

    private static IEnumerable<GeometryDrawing> Shapes(Drawing drawing) => drawing is GeometryDrawing shape
        ? new[] { shape }
        : drawing is DrawingGroup group ? group.Children.SelectMany(Shapes) : Enumerable.Empty<GeometryDrawing>();

    private static IEnumerable<DrawingGroup> Groups(DrawingGroup group) => new[] { group }
        .Concat(group.Children.OfType<DrawingGroup>().SelectMany(Groups));

    [AvaloniaTheory]
    [InlineData("Dots", 180, 120)] [InlineData("Impulse", 180, 120)] [InlineData("Seigaiha", 180, 120)]
    [InlineData("Dots", 240, 140)] [InlineData("Impulse", 240, 140)] [InlineData("Seigaiha", 240, 140)]
    [InlineData("Dots", 400, 180)] [InlineData("Impulse", 400, 180)] [InlineData("Seigaiha", 400, 180)]
    [InlineData("Doodle", 180, 120)] [InlineData("Doodle", 240, 140)] [InlineData("Doodle", 400, 180)]
    [InlineData("Rust Doodle", 180, 120)] [InlineData("Rust Doodle", 240, 140)] [InlineData("Rust Doodle", 400, 180)]
    public void MotifsFillTheFullBackgroundWithoutReservedTextBands(string pattern, double width, double height)
    {
        var drawing = Render(pattern, width, height);
        var shapes = Shapes(drawing).ToArray();
        Assert.NotEmpty(shapes);
        Assert.InRange(shapes.Length, 1, 80);
        var bounds = shapes.Select(s => s.Geometry!.Bounds).ToArray();
        Assert.True(bounds.Min(b => b.Top) < height * .25, "No obsolete top44 header exclusion.");
        Assert.True(bounds.Max(b => b.Bottom) > height * .8, "No obsolete bottom40% value exclusion.");
        Assert.True(bounds.Min(b => b.Left) < width * .2, "Motif must reach the left of the full card.");
        Assert.True(bounds.Max(b => b.Right) > width * .8, "Motif must reach the right of the full card.");
        // The StatWidget rounded outer Border is the only clipping owner. Natural
        // off-edge continuation is allowed, not internally cut into patched lanes.
        Assert.All(Groups(drawing), g => Assert.Null(g.ClipGeometry));
        Assert.Contains(Groups(drawing), g => g.Opacity > 0 && g.Opacity <= .22);
    }

    [AvaloniaTheory]
    [InlineData(180, 120)] [InlineData(240, 140)] [InlineData(480, 220)]
    [InlineData(800, 300)] [InlineData(4096, 2160)]
    public void DoodleIsAFreeformCompositionNotRowsOfRepeatedSymbols(double width, double height)
    {
        var shapes = Shapes(Render("Doodle", width, height)).ToArray();
        var gestures = shapes.Where(s => s.Pen != null && s.Brush == null).ToArray();
        Assert.InRange(gestures.Length, 8, 16);
        var bounds = gestures.Select(s => s.Geometry!.Bounds).ToArray();
        Assert.True(bounds.Select(b => Math.Round(b.Center.Y, 1)).Distinct().Count() >= 6);
        Assert.True(bounds.Max(b => b.Width) >= bounds.Min(b => b.Width) * 2);
        Assert.True(gestures.Select(s => s.Pen!.Thickness).Distinct().Count() >= 3);
        Assert.InRange(shapes.Length, 8, 80);
        for (var i = 0; i < bounds.Length; i++)
            for (var j = i + 1; j < bounds.Length; j++)
                Assert.False(bounds[i].Inflate(.5).Intersects(bounds[j].Inflate(.5)),
                    $"Gestures {i} and {j} collide: {bounds[i]} / {bounds[j]}");
    }

    [AvaloniaFact]
    public void DoodleRespondsToResizeOfTheSameControlWithoutIdleChanges()
    {
        var control = new WidgetDecoration { Pattern = "Doodle" };
        Rect[] At(double width, double height)
        {
            control.Measure(new Size(width, height));
            control.Arrange(new Rect(0, 0, width, height));
            var drawing = new DrawingGroup();
            using (var context = drawing.Open()) control.Render(context);
            return Shapes(drawing).Select(s => s.Geometry!.Bounds).ToArray();
        }
        var compact = At(180, 120);
        var wide = At(480, 220);
        Assert.True(wide.Length > compact.Length);
        Assert.True(wide.Max(b => b.Right) > compact.Max(b => b.Right) * 2);
        Assert.True(wide.Max(b => b.Bottom) > compact.Max(b => b.Bottom));
        Assert.Equal(wide, At(480, 220));
        Assert.Equal(compact, At(180, 120));
        Assert.InRange(At(4096, 2160).Length, 1, 80);
    }

    [AvaloniaTheory]
    [InlineData(40, 100)] [InlineData(120, 100)] [InlineData(180, 120)]
    [InlineData(240, 140)] [InlineData(400, 180)] [InlineData(480, 300)]
    public void LongValuesDoNotPunchAFullWidthBlankStripeIntoTheBackground(double width, double height)
    {
        var shapes = Shapes(Render("Doodle", width, height, value: "12345678901234567890 / 999999999 items")).ToArray();
        Assert.NotEmpty(shapes);
        Assert.True(shapes.Min(s => s.Geometry!.Bounds.Top) < height * .25);
        Assert.True(shapes.Max(s => s.Geometry!.Bounds.Bottom) > height * .8);
        Assert.Equal(Shapes(Render("Doodle", width, height)).Select(s => s.Geometry!.Bounds), shapes.Select(s => s.Geometry!.Bounds));
    }

    [AvaloniaTheory]
    [InlineData(0, 0)] [InlineData(3, 120)] [InlineData(180, 3)]
    public void DegenerateBoundsDrawNothing(double width, double height)
        => Assert.Empty(Shapes(Render("Doodle", width, height)));

    [AvaloniaFact]
    public void DoodleUsesLocalInkWeightsAndCurrentAccentWithoutSurfaceFill()
    {
        var drawing = Render("Doodle");
        var groups = Groups(drawing).ToArray();
        Assert.Contains(groups, g => g.Opacity == .55);
        Assert.Contains(groups, g => g.Opacity == .28);
        Assert.Contains(groups, g => g.Opacity <= .22 && g.Opacity > 0);
        Assert.All(Shapes(drawing), s =>
        {
            var brush = s.Pen?.Brush ?? s.Brush;
            Assert.Equal(Colors.MediumPurple, Assert.IsAssignableFrom<ISolidColorBrush>(brush).Color);
            if (s.Pen != null) Assert.Null(s.Brush);
        });
    }

    [AvaloniaTheory]
    [InlineData(240, 180, 1)] [InlineData(480, 360, 2)]
    [InlineData(1200, 180, 1)] [InlineData(240, 900, 240d / 180)]
    [InlineData(180, 120, 120d / 180)] [InlineData(240, 140, 140d / 180)]
    [InlineData(400, 180, 1)] [InlineData(1200, 240, 240d / 180)]
    [InlineData(4, 4, 4d / 180)]
    public void SeigaihaUsesOneUniformMinDimensionScale(double width, double height, double scale)
    {
        AssertSeigaiha(Render("Seigaiha", width, height), width, height, scale);
    }

    private static void AssertSeigaiha(DrawingGroup drawing, double width, double height, double scale)
    {
        // Preserve design.slint:2409-2414 circles; adapt one shared scale from 240x180.
        var shapes = Shapes(drawing).ToArray();
        Assert.Equal(5, shapes.Length);
        var expected = new[]
        {
            new Rect(width - 28 * scale, height - 28 * scale, 56 * scale, 56 * scale),
            new Rect(width - 52 * scale, height - 52 * scale, 104 * scale, 104 * scale),
            new Rect(width - 76 * scale, height - 76 * scale, 152 * scale, 152 * scale),
            new Rect(-20 * scale, -20 * scale, 40 * scale, 40 * scale),
            new Rect(-40 * scale, -40 * scale, 80 * scale, 80 * scale)
        };
        for (var i = 0; i < shapes.Length; i++)
        {
            var actual = shapes[i].Geometry!.Bounds;
            Assert.Equal(expected[i].X, actual.X, 8);
            Assert.Equal(expected[i].Y, actual.Y, 8);
            Assert.Equal(expected[i].Width, actual.Width, 8);
            Assert.Equal(expected[i].Height, actual.Height, 8);
            Assert.True(double.IsFinite(actual.X) && double.IsFinite(actual.Y)
                && double.IsFinite(actual.Width) && double.IsFinite(actual.Height));
        }
        Assert.All(shapes, s =>
        {
            // DrawingContext records DrawEllipse as PlatformGeometry, not EllipseGeometry.
            Assert.Equal(s.Geometry!.Bounds.Width, s.Geometry.Bounds.Height);
            Assert.Null(s.Brush);
            Assert.Equal(1.5 * scale, s.Pen!.Thickness, 8);
            Assert.True(double.IsFinite(s.Pen.Thickness) && s.Pen.Thickness > 0);
            Assert.Equal(Colors.MediumPurple, Assert.IsAssignableFrom<ISolidColorBrush>(s.Pen.Brush).Color);
        });
        IEnumerable<double> EffectiveOpacities(Drawing node, double parentOpacity = 1)
        {
            if (node is GeometryDrawing) yield return parentOpacity;
            if (node is DrawingGroup group)
                foreach (var child in group.Children)
                    foreach (var opacity in EffectiveOpacities(child, parentOpacity * group.Opacity))
                        yield return opacity;
        }
        Assert.Equal(new[] { .22, .20, .18, .18, .15 }, EffectiveOpacities(drawing));
        Assert.All(Groups(drawing), g => Assert.Null(g.ClipGeometry));
    }

    [AvaloniaFact]
    public void SeigaihaRespondsToResizeOfTheSameControlAndReturnsExactly()
    {
        var control = new WidgetDecoration { Pattern = "Seigaiha", Accent = Brushes.MediumPurple };
        DrawingGroup At(double width, double height)
        {
            control.Measure(new Size(width, height));
            control.Arrange(new Rect(0, 0, width, height));
            var drawing = new DrawingGroup();
            using (var context = drawing.Open()) control.Render(context);
            return drawing;
        }
        var reference = At(240, 180);
        AssertSeigaiha(reference, 240, 180, 1);
        AssertSeigaiha(At(480, 360), 480, 360, 2);
        AssertSeigaiha(At(1200, 180), 1200, 180, 1);
        AssertSeigaiha(At(240, 900), 240, 900, 240d / 180);
        var restored = At(240, 180);
        AssertSeigaiha(restored, 240, 180, 1);
        Assert.Equal(Shapes(reference).Select(s => s.Geometry!.Bounds),
            Shapes(restored).Select(s => s.Geometry!.Bounds));
        Assert.Equal(Shapes(restored).Select(s => s.Geometry!.Bounds),
            Shapes(At(240, 180)).Select(s => s.Geometry!.Bounds));
    }

    [AvaloniaTheory]
    [InlineData(0, 0)] [InlineData(3, 180)] [InlineData(240, 3)]
    public void SeigaihaTinyGuardDrawsNothing(double width, double height)
        => Assert.Empty(Shapes(Render("Seigaiha", width, height)));

    [AvaloniaFact]
    public void NativeSeigaihaUsesItsFiniteActualDecorationBounds()
    {
        var widget = new StatWidget { Value = "1234567890", Label = "EDITING" };
        var window = new Window { Width = 480, Height = 360, Content = widget };
        try
        {
            window.Show(); SettingsSidebarResizeTests.Flush(window);
            var decoration = Assert.Single(widget.GetVisualDescendants().OfType<WidgetDecoration>());
            decoration.Pattern = "Seigaiha";
            decoration.Surface = "Outline";
            decoration.Accent = Brushes.MediumPurple;
            foreach (var size in new[] { new Size(480, 360), new Size(240, 180), new Size(240, 900) })
            {
                window.Width = size.Width; window.Height = size.Height;
                SettingsSidebarResizeTests.Flush(window);
                var bounds = decoration.Bounds;
                Assert.True(double.IsFinite(bounds.Width) && double.IsFinite(bounds.Height));
                Assert.True(bounds.Width >= 4 && bounds.Height >= 4);
                var drawing = new DrawingGroup();
                using (var context = drawing.Open()) decoration.Render(context);
                AssertSeigaiha(drawing, bounds.Width, bounds.Height, Math.Min(bounds.Width, bounds.Height) / 180);
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(180, 120)] [InlineData(650, 240)]
    public void NativeWidgetClipsOnlyAtItsRoundedOuterBorder(double width, double height)
    {
        var widget = new StatWidget { Value = "12345678901234567890", Label = "EDITING", Suffix = "ITEMS" };
        var window = new Window { Width = width, Height = height, Content = widget };
        try
        {
            window.Show(); SettingsSidebarResizeTests.Flush(window);
            var decoration = Assert.Single(widget.GetVisualDescendants().OfType<WidgetDecoration>());
            var ancestors = decoration.GetVisualAncestors().OfType<Control>().TakeWhile(c => c != widget).ToArray();
            var outer = Assert.Single(ancestors, c => c.ClipToBounds);
            var border = Assert.IsType<Border>(outer);
            Assert.Equal("PART_Border", border.Name);
            Assert.True(border.CornerRadius.TopLeft > 0);
            Assert.Equal(border.Bounds.Width - border.BorderThickness.Left - border.BorderThickness.Right, decoration.Bounds.Width, 5);
            Assert.Equal(border.Bounds.Height - border.BorderThickness.Top - border.BorderThickness.Bottom, decoration.Bounds.Height, 5);
            Assert.False(decoration.ClipToBounds);
            Assert.Null(decoration.Clip);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData("Dots", 24)] [InlineData("Impulse", 14)]
    public void FullAreaMotifsStayBoundedAndDeterministic(string pattern, int count)
    {
        var first = Shapes(Render(pattern, 4096, 2160)).ToArray();
        Assert.Equal(count, first.Length);
        Assert.Equal(first.Select(s => s.Geometry!.Bounds), Shapes(Render(pattern, 4096, 2160)).Select(s => s.Geometry!.Bounds));
    }

    [AvaloniaTheory]
    [InlineData("None")] [InlineData("Unknown")]
    public void NoPatternMeansNoDecoration(string pattern) => Assert.Empty(Shapes(Render(pattern)));

    [AvaloniaTheory]
    [InlineData("None")] [InlineData("Doodle")] [InlineData("Seigaiha")]
    public void GaugeStillOverridesPatternWithoutHalftone(string pattern)
        => Assert.Single(Shapes(Render(pattern, surface: "Gauge")));
}
