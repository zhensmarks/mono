using System;
using System.Linq;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Styling;
using Avalonia.Threading;
using BMachine.UI.Views;
using Avalonia.Headless.XUnit;
using BMachine.UI.Models;
using BMachine.UI.ViewModels;
using Xunit;

namespace BMachine.UI.RegressionTests;

[Collection(RadialTestAppData.CollectionName)]
public sealed class RadialToolboxShortcutsTests
{
    private static void EnterSubmenu(RadialMenuViewModel vm, RadialMenuItem item) =>
        typeof(RadialMenuViewModel).GetMethod("TryEnterSubmenu", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(vm, new object[] { item });

    [AvaloniaFact]
    public void NativeLauncherOpensOnlyEnabledModuleShortcutsWithoutChangingScriptGroup()
    {
        using var appData = RadialTestAppData.Create();
        var radial = new RadialMenuViewModel(null);
        var launcher = new RadialMenuItem { ScriptPath = "psdbucin_v3.pyw", Angle = 90, HasSubmenu = true };
        EnterSubmenu(radial, launcher);
        var toolbox = new ToolboxViewModel();
        Assert.Equal(toolbox.Modules.Where(m => m.IsEnabled).Select(m => m.Name), radial.SubmenuItems.Select(m => m.FullName));
        Assert.All(radial.SubmenuItems, m => { Assert.Empty(m.ScriptPath); Assert.Empty(m.TabId); });

        var scriptGroup = new RadialMenuItem
        {
            IsGroupSubmenu = true, GroupMembers = new() { "_tb_FOOTNOTE.jsx" }, Angle = 45
        };
        EnterSubmenu(radial, scriptGroup);
        Assert.Equal("_tb_FOOTNOTE.jsx", Assert.Single(radial.SubmenuItems).ScriptPath);
    }

    [AvaloniaTheory]
    [InlineData("MANTRA BUCIN", ToolboxTab.PsdBucin)]
    [InlineData("MANTRA NAMA", ToolboxTab.MantraNama)]
    [InlineData("MANTRA GANDA", ToolboxTab.MantraGanda)]
    public void ReleasingOverModuleOpensItsRealToolboxWindow(string label, ToolboxTab target)
    {
        using var appData = RadialTestAppData.Create();
        var radial = new RadialMenuViewModel(null);
        var launcher = new RadialMenuItem { ScriptPath = "psdbucin_v3.pyw", HasSubmenu = true };
        EnterSubmenu(radial, launcher);
        var shortcut = Assert.Single(radial.SubmenuItems, item => item.FullName == label);
        var angle = shortcut.Angle * Math.PI / 180;
        radial.UpdateHighlight(new Point(160 + Math.Sin(angle) * 128, 160 - Math.Cos(angle) * 128), new Size(320, 320));
        Assert.Same(shortcut, radial.HighlightedItem);
        ToolboxWindow? opened = null;
        using var observer = Window.WindowOpenedEvent.AddClassHandler<ToolboxWindow>((window, _) => opened = window);
        var closeCount = 0;
        radial.RequestClose += () => closeCount++;
        // The regression host's stub font backend cannot load the bundled navigation font.
        var fontFallback = new Avalonia.Styling.Style(s => s.OfType<TextBlock>().Class("navLabel"))
        {
            Setters = { new Avalonia.Styling.Setter(TextBlock.FontFamilyProperty, Avalonia.Media.FontFamily.Default) }
        };
        Application.Current!.Styles.Add(fontFallback);
        try
        {
            radial.ExecuteHighlighted();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(1, closeCount);
            Assert.NotNull(opened);
            Assert.True(opened!.IsStandalone);
            Assert.Equal(target, opened.StandaloneModule);
            var toolbox = Assert.IsType<ToolboxViewModel>(opened.DataContext);
            Assert.True(toolbox.IsStandaloneMode);
            Assert.True(toolbox.IsOverlayOpen);
            Assert.False(toolbox.IsLauncherVisible);
            Assert.Equal(target, toolbox.CurrentTab);
            Assert.Empty(radial.SubmenuItems);
        }
        finally
        {
            opened?.Close();
            Application.Current.Styles.Remove(fontFallback);
        }
    }
}
