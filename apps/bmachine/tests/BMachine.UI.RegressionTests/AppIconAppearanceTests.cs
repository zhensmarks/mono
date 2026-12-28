using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.VisualTree;
using BMachine.UI.Services;
using Xunit;
using GlyphPath = Avalonia.Controls.Shapes.Path;

namespace BMachine.UI.RegressionTests;

public class AppIconAppearanceTests
{
    [AvaloniaFact]
    public void OpenWindowsFollowPackAndPreserveExplicitAndUnmappedIcons()
    {
        var pack = AppIconAppearance.Current;
        var originalPack = pack.Pack;
        var folder = Assert.IsType<StreamGeometry>(IconService.Resolve("IconFolder"));
        var close = Assert.IsType<StreamGeometry>(IconService.Resolve("IconX"));
        var brand = Assert.IsType<StreamGeometry>(IconService.Resolve("IconBrandGithub"));
        var explicitGlyph = Assert.IsType<StreamGeometry>(IconService.Resolve("RustIcon:lucide:settings"));
        var fixedFolder = new PathIcon { Data = folder };
        fixedFolder.Classes.Add("fixedGlyph");
        var chromeFolder = new PathIcon { Data = folder };
        var chromeClose = new PathIcon { Data = close };
        var brandIcon = new PathIcon { Data = brand };
        var explicitIcon = new PathIcon { Data = explicitGlyph };
        var first = new Window { Content = new StackPanel { Children = { chromeFolder, brandIcon, fixedFolder } } };
        var second = new Window { Content = new StackPanel { Children = { chromeClose, explicitIcon } } };
        static GlyphPath PathOf(PathIcon icon) => icon.GetVisualDescendants().OfType<GlyphPath>().Single();
        try
        {
            pack.Select("hairline");
            first.Show();
            second.Show();
            foreach (var id in IconService.Catalog.Packs.Select(p => p.Id))
            {
                pack.Select(id);
                SettingsSidebarResizeTests.Flush(first);
                SettingsSidebarResizeTests.Flush(second);
                Assert.Same(Assert.IsType<StreamGeometry>(IconService.Resolve($"RustIcon:{id}:folder")), PathOf(chromeFolder).Data);
                Assert.Same(Assert.IsType<StreamGeometry>(IconService.Resolve($"RustIcon:{id}:x")), PathOf(chromeClose).Data);
                Assert.NotNull(PathOf(chromeFolder).Fill);
                Assert.Null(PathOf(chromeFolder).Stroke);
                Assert.Same(brand, PathOf(brandIcon).Data);
                Assert.NotNull(PathOf(brandIcon).Stroke);
                Assert.Same(folder, PathOf(fixedFolder).Data);
                Assert.Same(explicitGlyph, PathOf(explicitIcon).Data);
                Assert.Null(PathOf(explicitIcon).Stroke);
            }
        }
        finally { first.Close(); second.Close(); pack.Pack = originalPack; }
    }
}
