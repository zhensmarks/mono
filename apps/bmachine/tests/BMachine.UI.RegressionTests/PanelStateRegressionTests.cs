using System.Xml.Linq;
using Avalonia.Controls;
using Avalonia.Media;
using BMachine.UI.Converters;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class DocPanelStatePolicyTests
{
    [Theory]
    [InlineData(0, false, false)]
    [InlineData(1, false, false)]
    [InlineData(2, false, false)]
    [InlineData(3, false, true)]
    [InlineData(3, true, false)]
    [InlineData(4, false, false)]
    public void DocTabIsVisibleOnlyWhenSelectedAndDocked(
        int selectedMode,
        bool isFloating,
        bool expected)
    {
        Assert.Equal(expected, DocPanelStatePolicy.IsVisibleInPanel(selectedMode, isFloating));
    }

    [Fact]
    public void PopOutFallsBackAndDockRestoresDocWhenUserHasNotChangedPanel()
    {
        var floating = DocPanelStatePolicy.ToggleFloating(
            isFloating: false,
            selectedActivityMode: DocPanelStatePolicy.DocActivityMode,
            lastNonDocActivityMode: 1,
            activityModeToRestore: null);

        Assert.True(floating.IsFloating);
        Assert.Equal(1, floating.SelectedActivityMode);
        Assert.Equal(1, floating.ActivityModeToRestore);
        Assert.False(DocPanelStatePolicy.IsVisibleInPanel(floating.SelectedActivityMode, floating.IsFloating));

        var docked = DocPanelStatePolicy.ToggleFloating(
            floating.IsFloating,
            floating.SelectedActivityMode,
            lastNonDocActivityMode: 1,
            floating.ActivityModeToRestore);

        Assert.False(docked.IsFloating);
        Assert.Equal(DocPanelStatePolicy.DocActivityMode, docked.SelectedActivityMode);
        Assert.Null(docked.ActivityModeToRestore);
        Assert.True(DocPanelStatePolicy.IsVisibleInPanel(docked.SelectedActivityMode, docked.IsFloating));
    }

    [Fact]
    public void DockDoesNotStealSelectionIfUserNavigatedWhileDocWasFloating()
    {
        var docked = DocPanelStatePolicy.ToggleFloating(
            isFloating: true,
            selectedActivityMode: 0,
            lastNonDocActivityMode: 0,
            activityModeToRestore: 1);

        Assert.False(docked.IsFloating);
        Assert.Equal(0, docked.SelectedActivityMode);
    }
}

public class PanelNavigationLayoutTests
{
    [Theory]
    [InlineData(true, true, 4)]
    [InlineData(true, false, 3)]
    [InlineData(false, true, 4)]
    [InlineData(false, false, 3)]
    public void HiddenTabsCollapseAndRemainingSlotsKeepEqualStarWidths(
        bool explorerVisible,
        bool docVisible,
        int expectedVisibleTabs)
    {
        var widths = PanelNavigationLayout.GetColumnWidths(explorerVisible, docVisible);

        Assert.Equal(PanelNavigationLayout.ColumnCount, widths.Length);
        Assert.Equal(expectedVisibleTabs, widths.Count(width => width.IsStar && width.Value == 1));
        Assert.Equal(explorerVisible, widths[1].IsAuto);
        // Explorer is an icon-only tab: its own column hugs the icon (Auto), not a star slot.
        Assert.Equal(explorerVisible, widths[0].IsAuto);
        Assert.Equal(!explorerVisible, widths[1].IsAbsolute && widths[1].Value == 0);
        Assert.Equal(!explorerVisible, widths[0].IsAbsolute && widths[0].Value == 0);
        Assert.Equal(!docVisible, widths[4].IsAbsolute && widths[4].Value == 0);
    }
}

public class TreeFontWeightRegressionTests
{
    [Theory]
    [InlineData(true, "Bold")]
    [InlineData(false, "Normal")]
    public void DirectoryNamesStayBoldAndFileNamesStayRegular(bool isDirectory, string expected)
    {
        var weight = RootFontWeightConverter.Instance.Convert(
            isDirectory,
            typeof(FontWeight),
            parameter: null,
            culture: System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal(expected, weight?.ToString());
    }
}

public class NavigationVisualRegressionTests
{
    private static string ReadRepoFile(string relativePath)
    {
        var current = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (System.IO.File.Exists(System.IO.Path.Combine(current.FullName, "WORKSPACES.md")))
                return System.IO.File.ReadAllText(System.IO.Path.Combine(current.FullName, relativePath));
            current = current.Parent;
        }

        throw new System.IO.DirectoryNotFoundException("Could not locate the mono repository root from the test output directory.");
    }

    [Fact]
    public void LogPanelRetainsVisibleOnlyExplorerDividerAndOutlinedNavigationContainer()
    {
        var view = ReadRepoFile("apps/bmachine/src/BMachine.UI/Views/LogPanelSidebar.axaml");

        Assert.Contains("BorderBrush=\"{DynamicResource NavigationDividerBrush}\"", view);
        Assert.Contains("ColumnDefinitions=\"Auto,Auto,*,*,*,*\"", view);
        Assert.DoesNotContain("MinWidth=\"336\"", view);
        Assert.DoesNotContain("ScrollViewer HorizontalScrollBarVisibility=\"Auto\"", view);
        Assert.Contains("x:Name=\"ExplorerLogSeparator\"", view);
        Assert.Contains("Classes=\"navigationSeparator\"", view);
        Assert.Contains("IsVisible=\"{Binding IsOutputExplorerVisible}\"", view);
        Assert.Contains("x:Name=\"DocPanelTab\"", view);
        Assert.Contains("Text=\"{loc:Loc Key=logpanel.tab.documentShort}\" Classes=\"navLabel\"", view);
        // TONE duduk tepat di sebelah DOC.
        Assert.Contains("x:Name=\"TonePanelTab\"", view);
        Assert.Contains("Text=\"{loc:Loc Key=logpanel.tab.toneShort}\" Classes=\"navLabel\"", view);
        Assert.Contains("<Binding Path=\"!BatchVM.IsDocFloating\"/>", view);
        Assert.Contains("<Binding Path=\"IsDocTabEnabled\"/>", view);
    }

    [Fact]
    public void DashboardSeparatesTheAccountGroupAndIconTargetsRemainAtLeast32Px()
    {
        var dashboard = ReadRepoFile("apps/bmachine/src/BMachine.UI/Views/DashboardView.axaml");
        var designSystem = ReadRepoFile("apps/bmachine/src/BMachine.UI/Styles/BMachineDesignSystem.axaml");

        // Profile now separates from HOME/BATCH/LOCKER as a standalone far-left circular avatar chip.
        var document = XDocument.Parse(dashboard);
        var band = Assert.Single(document.Descendants(), e => HasClass(e, "navBand"));
        Assert.Equal("{DynamicResource NavigationDividerBrush}", (string?)band.Attribute("BorderBrush"));
        var tabs = band.Descendants().Where(e => e.Name.LocalName == "RadioButton").ToArray();
        Assert.Equal(new[]
        {
            "{loc:Loc Key=dashboardui.home}",
            "{loc:Loc Key=dashboardui.batch}",
            "{loc:Loc Key=dashboardui.locker}"
        }, tabs.Select(t => (string?)t.Elements().Single(e => e.Name.LocalName == "TextBlock").Attribute("Text")));
        Assert.All(tabs, t => Assert.Equal("NavTabs", (string?)t.Attribute("GroupName")));
        var profile = Assert.Single(document.Descendants(), e => HasClass(e, "navAvatarChip"));
        Assert.DoesNotContain(band, profile.Ancestors());
        Assert.Contains("Classes=\"ghost navChip navAvatarChip\"", dashboard);
        Assert.Contains("HorizontalAlignment=\"Left\"", dashboard);
        Assert.Contains("x:Name=\"ProfileNavAvatarFrame\"", dashboard);
        Assert.Contains("Button.IconBtn, Button.iconBtn", designSystem);
        Assert.Contains("Style Selector=\"Button.docTool\"", designSystem);
        Assert.Contains("MinWidth\" Value=\"32\"", designSystem);
        Assert.Contains("MinHeight\" Value=\"32\"", designSystem);

        static bool HasClass(XElement element, string name) =>
            ((string?)element.Attribute("Classes"))?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Contains(name) == true;
    }

    [Theory]
    [InlineData("LightTheme.axaml", "#121212")]
    [InlineData("DarkTheme.axaml", "#FFFFFF")]
    public void RadialHoveredItemUsesThemeContrastForeground(string themeFile, string expectedColor)
    {
        var theme = ReadRepoFile($"apps/bmachine/src/BMachine.UI/Themes/{themeFile}");
        var radial = ReadRepoFile("apps/bmachine/src/BMachine.UI/Views/RadialMenuWindow.axaml");
        var designSystem = ReadRepoFile("apps/bmachine/src/BMachine.UI/Styles/BMachineDesignSystem.axaml");

        Assert.Contains($"x:Key=\"RadialMenuHoverForegroundBrush\" Color=\"{expectedColor}\"", theme);
        Assert.Contains("Classes.highlighted=\"{Binding IsHighlighted}\"", radial);
        Assert.Contains("Button.MenuButton.highlighted", radial);
        Assert.Contains("DynamicResource RadialMenuHoverForegroundBrush", radial);
        Assert.Contains("Button PathIcon", designSystem);
        Assert.Contains("RelativeSource AncestorType=Button", designSystem);
        Assert.DoesNotContain("PathIcon Data=\"{Binding Icon}\" Width=\"18\" Height=\"18\" Foreground=", radial);
    }

    [Fact]
    public void FloatingDocUsesCustomNoChromeStyleWithoutForcingTopmost()
    {
        var floatingWindow = ReadRepoFile("apps/bmachine/src/BMachine.UI/Views/DocFloatingWindow.axaml");

        Assert.Contains("WindowStartupLocation=\"Manual\"", floatingWindow);
        Assert.Contains("SystemDecorations=\"Full\"", floatingWindow);
        Assert.Contains("Topmost=\"False\"", floatingWindow);
        Assert.Contains("ExtendClientAreaChromeHints=\"NoChrome\"", floatingWindow);
        Assert.Contains("PointerPressed=\"OnDragRegionPointerPressed\"", floatingWindow);
    }

    [Fact]
    public void BatchAutoReplacePassesPathsAndUsesSilentScriptMode()
    {
        var batchViewModel = ReadRepoFile("apps/bmachine/src/BMachine.UI/ViewModels/BatchViewModel.cs");
        var replaceScript = ReadRepoFile("apps/bmachine/Scripts/Action/replace.jsx");

        Assert.Contains("BatchAutoReplace = true", batchViewModel);
        Assert.Contains("bmachine_replace_auto_", batchViewModel);
        Assert.Contains("BMachineBatchContext", batchViewModel);
        Assert.Contains("$.global.BMachineBatchContext", replaceScript);
        Assert.Contains("bmachineContext.BatchAutoReplace === true", replaceScript);
        Assert.Contains("runReplacementLogic(pairOut, pairIn, true, true)", replaceScript);
        Assert.DoesNotContain("doc.close(SaveOptions.SAVECHANGES)", replaceScript);
        Assert.Contains("showCombinedReport(allResults, \"standard\")", replaceScript);
        Assert.Contains("writeReplaceErrorResult", replaceScript);
    }

    [Fact]
    public void BatchContextMenusExposeAutoReplaceWithoutManualReplace()
    {
        var dashboard = ReadRepoFile("apps/bmachine/src/BMachine.UI/Views/DashboardView.axaml");

        Assert.Equal(6, System.Text.RegularExpressions.Regex.Matches(dashboard, "Header=\\\"\\{loc:Loc Key=dashboardui.replaceAuto\\}\\\"").Count);
        Assert.DoesNotContain("dashboardui.replaceManual", dashboard);
        Assert.DoesNotContain("ReplaceSourceManualCommand", dashboard);
        Assert.DoesNotContain("ReplaceOutputManualCommand", dashboard);
    }

    [Fact]
    public void LogPanelNavigationUsesDashboardScaleLabelsAndActiveIndicator()
    {
        var sidebar = ReadRepoFile("apps/bmachine/src/BMachine.UI/Views/LogPanelSidebar.axaml");
        var dashboard = ReadRepoFile("apps/bmachine/src/BMachine.UI/Views/DashboardView.axaml");
        var navigationStyles = ReadRepoFile("apps/bmachine/src/BMachine.UI/Styles/TrelloNavigation.axaml");

        Assert.Contains("Text=\"{loc:Loc Key=logpanel.tab.log}\" Classes=\"navLabel\"", sidebar);
        Assert.Contains("Text=\"{loc:Loc Key=logpanel.tab.master}\" Classes=\"navLabel\"", sidebar);
        Assert.Contains("Text=\"{loc:Loc Key=logpanel.tab.documentShort}\" Classes=\"navLabel\"", sidebar);
        Assert.Contains("Classes=\"TrelloBoardTab CompactTab\"", dashboard);
        Assert.Contains("BorderBrush=\"{DynamicResource NavigationDividerBrush}\"", dashboard);
        Assert.Contains("x:Name=\"LogPanelResizeHandle\"", dashboard);
        Assert.Contains("Width=\"8\" Margin=\"0,8,0,8\"", dashboard);
        Assert.DoesNotContain("Width=\"2\" HorizontalAlignment=\"Center\" VerticalAlignment=\"Stretch\"", dashboard);
        Assert.Contains("RadioButton.TrelloBoardTab:checked /template/ Border#PART_Indicator", navigationStyles);
        // Indicator sits on the bottom edge inside the template (was an overflow margin of -8 before).
        Assert.Contains("Name=\"PART_Indicator\"", navigationStyles);
        Assert.Contains("VerticalAlignment=\"Bottom\"", navigationStyles);
        Assert.DoesNotContain("Margin=\"0,0,-8,0\"", navigationStyles);
    }

    [Fact]
    public void FloatingDocCancelsPendingBoundsSaveWithoutDirectCtsCancelInOnClosing()
    {
        var codeBehind = ReadRepoFile("apps/bmachine/src/BMachine.UI/Views/DocFloatingWindow.axaml.cs");
        var onClosing = codeBehind[(codeBehind.IndexOf("protected override void OnClosing", StringComparison.Ordinal))..];

        Assert.Contains("CancelPendingBoundsSave();", onClosing);
        Assert.DoesNotContain("_boundsSaveCts?.Cancel()", onClosing);
    }

    [Fact]
    public void DocPanelKeepsVisibleBordersAndComfortableLogoActionTargets()
    {
        var docPanel = ReadRepoFile("apps/bmachine/src/BMachine.UI/Views/DocPanelView.axaml");

        Assert.Contains("BorderBrush=\"{DynamicResource BorderDefaultBrush}\"", docPanel);
        Assert.Contains("Style Selector=\"Button.logoAction\"", docPanel);
        Assert.Contains("MinWidth\" Value=\"32\"", docPanel);
        Assert.Contains("MinHeight\" Value=\"32\"", docPanel);
        Assert.Contains("Button.logoAction:pointerover", docPanel);
        Assert.Contains("PathIcon Data=\"{StaticResource IconClipboard}\" Width=\"14\" Height=\"14\"", docPanel);
    }

    [Fact]
    public void BatchAutoReplaceKeepsProcessedDocumentsOpen()
    {
        var jsx = ReadRepoFile("apps/bmachine/Scripts/Action/replace.jsx");
        var batchStart = jsx.IndexOf("if (bmachineContext && bmachineContext.BatchAutoReplace === true)", StringComparison.Ordinal);
        var batchEnd = jsx.IndexOf("// === UI CONFIG ===", batchStart, StringComparison.Ordinal);
        var batchBranch = jsx[batchStart..batchEnd];

        Assert.Contains("runReplacementLogic(pairOut, pairIn, true, true)", batchBranch);
        Assert.DoesNotContain("while (app.documents.length > 0)", batchBranch);
        Assert.DoesNotContain("app.activeDocument.close(SaveOptions.DONOTSAVECHANGES)", batchBranch);
    }

    [Fact]
    public void BatchReplaceJsxAvoidsReservedInPropertyForExtendScript()
    {
        var jsx = ReadRepoFile("apps/bmachine/Scripts/Action/replace.jsx");

        Assert.Contains("inputFolder: pInFolder", jsx);
        Assert.DoesNotContain("in: pInFolder", jsx);
        Assert.Contains("batchPairs[pi].inputFolder", jsx);
    }

    [Fact]
    public void MultiSelectReplaceSynchronizesSelectionAfterPointerRelease()
    {
        var codeBehind = ReadRepoFile("apps/bmachine/src/BMachine.UI/Views/DashboardView.axaml.cs");

        Assert.Contains("sourceTree.PointerReleased += OnBatchTreePointerReleased;", codeBehind);
        Assert.Contains("outputTree.PointerReleased += OnBatchTreePointerReleased;", codeBehind);
        Assert.Contains("sourceTree.AddHandler(PointerPressedEvent, OnBatchTreePointerPressed, RoutingStrategies.Tunnel", codeBehind);
        Assert.Contains("outputTree.AddHandler(PointerPressedEvent, OnBatchTreePointerPressed, RoutingStrategies.Tunnel", codeBehind);
        Assert.Contains("RestoreBatchTreeSelection", codeBehind);
        Assert.Contains("UpdateSelectedSourceItems(tree.SelectedItems)", codeBehind);
        Assert.Contains("UpdateSelectedOutputItems(tree.SelectedItems)", codeBehind);
    }

    [Fact]
    public void ImagePreviewCopyWritesBitmapForDocLogoPaste()
    {
        var lightbox = ReadRepoFile("apps/bmachine/src/BMachine.UI/Views/ImageLightboxWindow.axaml");
        var codeBehind = ReadRepoFile("apps/bmachine/src/BMachine.UI/Views/ImageLightboxWindow.axaml.cs");
        var batchVm = ReadRepoFile("apps/bmachine/src/BMachine.UI/ViewModels/BatchViewModel.cs");

        Assert.Contains("Click=\"OnCopyImageClick\"", lightbox);
        Assert.Contains("ToolTip.Tip=\"{loc:Loc Key=lightbox.copyImage}\"", lightbox);
        Assert.Contains("SetBitmapAsync", codeBehind);
        Assert.Contains("PasteLogo", batchVm);
    }

    [Fact]
    public void TablerDictionaryRetainsLegacyIconKeysAndNewPickerIcons()
    {
        var icons = ReadRepoFile("apps/bmachine/src/BMachine.UI/Styles/TablerIcons.axaml");
        var picker = ReadRepoFile("apps/bmachine/src/BMachine.UI/Assets/Icons/LegacyIconKeys.json"); // Picker catalog, no longer a hardcoded list in the window.

        foreach (var key in new[]
        {
            "IconEye", "IconEyeOff", "IconFilter", "IconLayers", "IconList", "IconLogin", "IconLogout", "IconMap",
            "IconGraduation", "IconImageSimple", "IconMessageSquare", "IconSettingsCircle", "IconSettingsSimple", "IconUploadCloud", "IconZap",
            "IconLogIn", "IconLogOut"
        })
        {
            Assert.Contains($"x:Key=\"{key}\"", icons);
        }

        foreach (var key in new[] { "IconEye", "IconEyeOff", "IconFilter", "IconLayers", "IconList", "IconLogin", "IconLogout", "IconMap" })
        {
            Assert.Contains($"\"{key}\"", picker);
        }
    }
    [Fact]
    public void RadialGroupMembersAreEditableAndFollowMetadata()
    {
        var view = ReadRepoFile("apps/bmachine/src/BMachine.UI/Views/SettingsView.axaml");
        var vm = ReadRepoFile("apps/bmachine/src/BMachine.UI/ViewModels/RadialMenuViewModel.cs");
        var settings = ReadRepoFile("apps/bmachine/src/BMachine.UI/ViewModels/SettingsViewModel.cs");

        // Baris anggota grup bisa diubah nama/kode/ikonnya.
        Assert.Contains("ItemsSource=\"{Binding MemberItems}\"", view);
        Assert.Contains("ToggleEditCommand", view);
        Assert.Contains("PickIconCommand", view);
        Assert.Contains("SaveRenameCommand", view);
        Assert.Contains("BuildMemberItems", settings);

        // Nama/kode/ikon anggota grup di roda diambil dari metadata, bukan nama file mentah.
        Assert.Contains("MemberDisplay", vm);
        Assert.Contains(".Select(MemberDisplay)", vm);
    }
    [Fact]
    public void MasterScriptRowHasEyeToggleForBatchTabVisibility()
    {
        var view = ReadRepoFile("apps/bmachine/src/BMachine.UI/Views/SettingsView.axaml");
        var settings = ReadRepoFile("apps/bmachine/src/BMachine.UI/ViewModels/SettingsViewModel.cs");
        var batch = ReadRepoFile("apps/bmachine/src/BMachine.UI/ViewModels/BatchViewModel.cs");

        // Tombol ikon mata di baris MASTER SCRIPT, per skrip (CommandParameter = item).
        Assert.Contains("ToggleBatchVisibilityCommand", view);
        Assert.Contains("IsShownInBatch", view);
        Assert.Contains("IconEye}" , view);
        Assert.Contains("IconEyeOff}" , view);
        Assert.Contains("CommandParameter=\"{Binding}\"", view);

        // Perintahnya menyimpan status ke scripts.json (key enabled) dan memberi tahu Batch.
        Assert.Contains("private void ToggleBatchVisibility(ScriptItem? item)", settings);
        Assert.Contains("cfg.Enabled = shown;", settings);
        Assert.Contains("IsShownInBatch = config.Enabled", settings);

        // Baris tombol tab BATCH menghormati status itu.
        Assert.Contains("if (hasAlias && !config!.Enabled) continue;", batch);
    }
}

public class TonePanelRegressionTests
{
    private static string ReadRepoFile(string relativePath)
    {
        var current = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (System.IO.File.Exists(System.IO.Path.Combine(current.FullName, "WORKSPACES.md")))
                return System.IO.File.ReadAllText(System.IO.Path.Combine(current.FullName, relativePath));
            current = current.Parent;
        }

        throw new System.IO.DirectoryNotFoundException("Could not locate the mono repository root from the test output directory.");
    }

    [Fact]
    public void ToneModeIsDedicatedAndDoesNotShowTheDocPanel()
    {
        Assert.Equal(4, DocPanelStatePolicy.ToneActivityMode);
        Assert.NotEqual(DocPanelStatePolicy.DocActivityMode, DocPanelStatePolicy.ToneActivityMode);
        Assert.False(DocPanelStatePolicy.IsVisibleInPanel(DocPanelStatePolicy.ToneActivityMode, isFloating: false));
        Assert.False(DocPanelStatePolicy.IsVisibleInPanel(DocPanelStatePolicy.ToneActivityMode, isFloating: true));
    }

    [Fact]
    public void TonePanelExposesPasteSendAndPerTabLayers()
    {
        var view = ReadRepoFile("apps/bmachine/src/BMachine.UI/Views/TonePanelView.axaml");

        Assert.Contains("{Binding BatchVM.PasteToneCommand}", view);
        Assert.Contains("{Binding BatchVM.SendToneCommand}", view);
        Assert.Contains("{Binding BatchVM.ActiveToneTab.Layers}", view);
        Assert.Contains("{Binding BatchVM.ToneTabs}", view);
        Assert.Contains("Text=\"{loc:Loc Key=utilityextra.tone.paste}\"", view);
        Assert.Contains("Text=\"{loc:Loc Key=utilityextra.tone.send}\"", view);
        Assert.Contains("{Binding !BatchVM.HasToneLayers}", view);
    }

    [Fact]
    public void ToneCommandsNeverLetPhotoshopLaunchErrorsEscape()
    {
        // Regresi: Process.Start("photoshop") melempar Win32Exception; kalau bocor
        // ke dispatcher lewat AsyncRelayCommand, seluruh aplikasi ikut mati.
        var vm = ReadRepoFile("apps/bmachine/src/BMachine.UI/ViewModels/BatchViewModel.cs");
        var start = vm.IndexOf("private async Task PasteTone()", System.StringComparison.Ordinal);
        Assert.True(start >= 0, "PasteTone() tidak ditemukan");
        var end = vm.IndexOf("private static (List<ToneLayerItem> Layers", start, System.StringComparison.Ordinal);
        Assert.True(end > start, "batas akhir blok TONE tidak ditemukan");

        var toneRegion = vm[start..end];
        Assert.Contains("catch (Exception ex)", toneRegion);
        Assert.Contains("Exe Photoshop tidak ditemukan", toneRegion);
        Assert.DoesNotContain("RunJsxInPhotoshop(scriptPath, await ResolvePhotoshopExeAsync())", toneRegion);
    }

    [Fact]
    public void ToneScriptsKeepTheRoundTripFieldContract()
    {
        // PASTE TONE = SIMPAN TONE ala jendela INSTAN TONE (master_creator):
        // Photoshop menyalin layer yang diblok (copy native) lalu paste ke slot
        // PSD internal, kanvas slot sama dengan dokumen sumber supaya Paste In
        // Place nanti mendarat di posisi yang sama.
        // Rebuild dari descriptor JSON tidak bisa dipakai: layer adjustment
        // legacy (legacyContentData) gagal di "Mk  " (program error).
        var get = ReadRepoFile("apps/bmachine/Scripts/Action/_TONE_GET.jsx");
        Assert.Contains("/BMachine.v2/tone_capture.json", get);
        Assert.Contains("/BMachine.v2/tone_cache.psd", get);
        Assert.Contains("nameHex", get);
        Assert.Contains("kind", get);
        // Copy native (Ctrl+C) + paste ke slot, bukan Dplc / terjemahan index.
        Assert.Contains("charIDToTypeID(\"copy\")", get);
        Assert.Contains("charIDToTypeID(\"past\")", get);
        Assert.DoesNotContain("targetLayers", get);
        Assert.DoesNotContain("toStream()", get);
        // doc.activeLayers tidak dipakai: di PS 2020 properti itu undefined.
        Assert.DoesNotContain("doc.activeLayers", get);
        // Kanvas slot = ukuran dokumen sumber (Paste In Place butuh ini).
        Assert.Contains("app.documents.add(doc.width, doc.height, doc.resolution", get);
        // Daftar layer di UI dibaca dari isi dokumen cache supaya selalu sama
        // dengan yang dikirim SEND.
        Assert.Contains("cacheDoc.layers", get);
        Assert.Contains("cacheIndex", get);
        // saveAs menyimpan dokumen AKTIF: tanpa baris ini yang tersimpan
        // adalah dokumen sumber utuh (semua layer), bukan cache pilihan user.
        Assert.Contains("app.activeDocument = cacheDoc", get);
        Assert.Contains("LayerKind.NORMAL", get);
        Assert.Contains("LayerKind.TEXT", get);
        Assert.Contains("LayerKind.SMARTOBJECT", get);

        var send = ReadRepoFile("apps/bmachine/Scripts/Action/_TONE_SEND.jsx");
        // Layer yang di-X di tab TONE tidak boleh ikut terkirim.
        Assert.Contains("tone_keep.json", send);
        Assert.Contains("keepSet", send);
        Assert.Contains("/BMachine.v2/tone_cache.psd", send);
        Assert.Contains("tone_send.json", send);
        Assert.DoesNotContain("fromStream", send);
        // TEMPEL TONE = Delete + Paste In Place + Create Clipping Mask,
        // persis seperti action Shift+F4 di INSTAN TONE.
        Assert.Contains("stringIDToTypeID(\"selectAllLayers\")", send);
        Assert.Contains("charIDToTypeID(\"copy\")", send);
        Assert.Contains("charIDToTypeID(\"Dlt \")", send);
        Assert.Contains("pasteInPlace", send);
        Assert.Contains("fresh[f].grouped = true", send);
    }
}
