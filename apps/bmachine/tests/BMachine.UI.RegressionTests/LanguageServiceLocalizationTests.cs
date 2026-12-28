using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using BMachine.UI.Localization;
using BMachine.UI.Services;
using Xunit;

namespace BMachine.UI.RegressionTests;

[CollectionDefinition("Localization runtime", DisableParallelization = true)]
public sealed class LocalizationRuntimeCollection { }

public abstract class LocalizationRuntimeTestBase : IDisposable
{
    private readonly LanguageService? _previous = LocalizationRuntime.Current;
    public void Dispose() => LocalizationRuntime.SetCurrent(_previous);
}

[Collection("Localization runtime")]
public sealed class LanguageServiceLocalizationTests : LocalizationRuntimeTestBase
{
    [AvaloniaFact]
    public async Task LanguageSwitchChangesCuratedContextualCopyAndNotifiesExistingBindings()
    {
        var database = new FakeDatabase();
        var service = new LanguageService(database);
        var notifications = new List<string?>();
        service.PropertyChanged += (_, e) => notifications.Add(e.PropertyName);

        await service.SetLanguageAsync("en-US");
        Assert.Equal("Save changes", service["common.action.saveChanges"]);
        notifications.Clear();

        await service.SetLanguageAsync("id-ID");

        Assert.Equal("Simpan perubahan", service["common.action.saveChanges"]);
        Assert.Contains("Item[]", notifications);
        Assert.Equal("id-ID", service.CurrentLanguage.Name);
        Assert.Equal("id-ID", await database.GetAsync<string>("Settings.Language"));
    }

    [AvaloniaFact]
    public async Task IndonesianCopyKeepsFamiliarWorkTermsButLocalizesTheActionNaturally()
    {
        var service = new LanguageService(new FakeDatabase());
        await service.SetLanguageAsync("en-US");
        Assert.Equal("Back up files", service["explorer.action.backupFiles"]);
        Assert.Equal("Copied 3 files", service.FormatCount("explorer.copy.success", 3));
        Assert.Equal("Copy to clipboard", service["common.action.copyToClipboard"]);

        await service.SetLanguageAsync("id-ID");
        Assert.Equal("Cadangkan file", service["explorer.action.backupFiles"]);
        Assert.Equal("Berhasil menyalin 3 file", service.FormatCount("explorer.copy.success", 3));
        Assert.Equal("Salin ke clipboard", service["common.action.copyToClipboard"]);
    }

    [AvaloniaFact]
    public async Task ShellAndSystemMenusHaveCuratedCopyInBothLocales()
    {
        var service = new LanguageService(new FakeDatabase());
        await service.SetLanguageAsync("en-US");
        Assert.Equal("Exit BMachine?", service.GetString("shell.exit.title"));
        Assert.Equal("Select all", service.GetString("common.context.selectAll"));
        Assert.Equal("BMachine is ready.", service.GetString("shell.startup.ready"));

        await service.SetLanguageAsync("id-ID");
        Assert.Equal("Keluar dari BMachine?", service.GetString("shell.exit.title"));
        Assert.Equal("Pilih semua", service.GetString("common.context.selectAll"));
        Assert.Equal("BMachine siap digunakan.", service.GetString("shell.startup.ready"));
    }

    [AvaloniaFact]
    public async Task UnsupportedLocaleFallsBackToCanonicalEnglishCulture()
    {
        var database = new FakeDatabase();
        var service = new LanguageService(database);

        await service.SetLanguageAsync("fr-FR");

        Assert.Equal("en-US", service.CurrentLanguage.Name);
        Assert.Equal("en-US", await database.GetAsync<string>("Settings.Language"));
        Assert.Equal("Choose folder", service["explorer.folder.choose"]);
    }

    [AvaloniaFact]
    public async Task FormatWithFallbackUsesActiveCultureAndKeepsFallbackWhenKeyIsMissing()
    {
        var service = new LanguageService(new FakeDatabase());
        await service.SetLanguageAsync("id-ID");

        Assert.Equal("Nilai: 1.234,5", service.FormatWithFallback("missing.test.localizedNumber", "Nilai: {0:N1}", 1234.5));
        Assert.Contains("missing.test.localizedNumber", service.MissingKeys);
    }

    [AvaloniaFact]
    public async Task CountFormattingUsesNaturalPluralFormsAndActiveCulture()
    {
        var service = new LanguageService(new FakeDatabase());
        await service.SetLanguageAsync("en-US");
        Assert.Equal("Copied 1 file", service.FormatCount("explorer.copy.success", 1));
        Assert.Equal("History (7)", service.Format("platformui.taskHistoryHeader", 7));
        Assert.Equal("2 adjustment layers ready to send.", service.FormatCount("workflowmsg.batch.toneLayerCount", 2));
        Assert.Equal("Enter the same password in both fields.", service["lockermsg.lockerPasswordRequired"]);
        Assert.Equal("Delete column 'Roster' and all of its data?", service.Format("workflowops.dialog.deleteColumnBody", "Roster"));
        Assert.Equal("1,234.5", service.FormatNumber(1234.5));
        await service.SetLanguageAsync("id-ID");
        Assert.Equal("Riwayat (7)", service.Format("platformui.taskHistoryHeader", 7));
        Assert.Equal("2 adjustment layer siap dikirim.", service.FormatCount("workflowmsg.batch.toneLayerCount", 2));
        Assert.Equal("Isi kedua kolom dengan kata sandi yang sama.", service["lockermsg.lockerPasswordRequired"]);
        Assert.Equal("Hapus kolom 'Roster' beserta seluruh datanya?", service.Format("workflowops.dialog.deleteColumnBody", "Roster"));
        Assert.Equal("1.234,5", service.FormatNumber(1234.5));
        Assert.Equal("Berhasil menyalin 2 file", service.FormatCount("explorer.copy.success", 2));
    }

    [AvaloniaFact]
    public void EmbeddedCataloguesHaveParityValidPlaceholdersAndNoEmptyCopy()
        => Assert.Empty(LocalizationCatalog.ValidateEmbeddedCatalogues());
}

[Collection("Localization runtime")]
public sealed class LocalizationMarkupExtensionTests : LocalizationRuntimeTestBase
{
    [AvaloniaFact]
    public async Task BindingCreatedBeforeRuntimeServiceIsInstalledBecomesLocalizedLater()
    {
        var previous = LocalizationRuntime.SetCurrent(null);
        var text = new TextBlock();
        using var binding = text.Bind(TextBlock.TextProperty,
            new LocExtension { Key = "shell.exit.title" }.ProvideValue(null!));
        try
        {
            var service = new LanguageService(new FakeDatabase());
            await service.SetLanguageAsync("id-ID");
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Keluar dari BMachine?", text.Text);
        }
        finally
        {
            LocalizationRuntime.SetCurrent(previous);
        }
    }

    [AvaloniaFact]
    public async Task ExistingTextBlockUpdatesWhenLanguageChanges()
    {
        var service = new LanguageService(new FakeDatabase());
        await service.SetLanguageAsync("en-US");
        var previous = LocalizationRuntime.SetCurrent(service);
        var text = new TextBlock();
        using var binding = text.Bind(TextBlock.TextProperty,
            new LocExtension { Key = "common.action.saveChanges" }.ProvideValue(null!));
        try
        {
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Save changes", text.Text);
            await service.SetLanguageAsync("id-ID");
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Simpan perubahan", text.Text);
        }
        finally
        {
            LocalizationRuntime.SetCurrent(previous);
        }
    }
}

[Collection("Localization runtime")]
public sealed class LocalizationStartupTests : LocalizationRuntimeTestBase
{
    [AvaloniaFact]
    public async Task PersistedLanguageIsLoadedBeforeLocalizedViewIsCreated()
    {
        var database = new FakeDatabase();
        await database.SetAsync("Settings.Language", "id-ID");
        var service = new LanguageService(database);
        await service.InitializeAsync();

        var previous = LocalizationRuntime.SetCurrent(service);
        try
        {
            var text = new TextBlock();
            using var binding = text.Bind(TextBlock.TextProperty,
                new LocExtension { Key = "explorer.folder.choose" }.ProvideValue(null!));
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Pilih folder", text.Text);
        }
        finally
        {
            LocalizationRuntime.SetCurrent(previous);
        }
    }
}

[Collection("Localization runtime")]
public sealed class StartupLocalizationTests : LocalizationRuntimeTestBase
{
    [AvaloniaFact]
    public async Task BootstrapProgressUsesSelectedLanguage()
    {
        var database = new FakeDatabase();
        await database.SetAsync("Settings.Language", "id-ID");
        var service = new LanguageService(database);
        await service.InitializeAsync();
        var status = new List<string>();
        await new Bootstrapper(database, service).InitializeAsync(
            status: new StatusRecorder(status), allowExternalIntegrations: false);
        Assert.Contains("Menghubungkan database SQLite…", status);
        Assert.DoesNotContain("Connecting to SQLite database…", status);
    }
}

internal sealed class StatusRecorder(List<string> values) : IProgress<string>
{
    public void Report(string value) => values.Add(value);
}

[Collection("Localization runtime")]
public sealed class LocalizationCoverageTests : LocalizationRuntimeTestBase
{
    [AvaloniaFact]
    public void UserInterfaceResourcesAreIncludedInBothLocales()
    {
        var result = LocalizationCatalog.ValidateEmbeddedCatalogues();
        Assert.Empty(result);
    }

    [AvaloniaFact]
    public void XamlAndLocalizationServiceReferencesResolveFromRegisteredCatalogues()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "WORKSPACES.md")))
            root = root.Parent;
        Assert.NotNull(root);

        var source = Path.Combine(root!.FullName, "apps", "bmachine", "src");
        var keys = new HashSet<string>(StringComparer.Ordinal);
        var locMarkup = new System.Text.RegularExpressions.Regex(@"\{loc:Loc\s+Key=([A-Za-z0-9._-]+)", System.Text.RegularExpressions.RegexOptions.Compiled);
        var languageBinding = new System.Text.RegularExpressions.Regex(@"Language\[([^\]\s]+)\]", System.Text.RegularExpressions.RegexOptions.Compiled);
        var serviceCall = new System.Text.RegularExpressions.Regex(@"(?:(?:LocalizationRuntime\.Current\?\.|_languageService\.)(?:GetString|Format|FormatWithFallback)|(?<![A-Za-z0-9_])GetString|(?<![A-Za-z0-9_])L)\(\s*""([A-Za-z0-9._-]+)""", System.Text.RegularExpressions.RegexOptions.Compiled);
        var textHelperCall = new System.Text.RegularExpressions.Regex(@"(?<![A-Za-z0-9_])(?:Text|Copy)\(\s*""([A-Za-z0-9._-]+)""", System.Text.RegularExpressions.RegexOptions.Compiled);
        var mantraFormatCall = new System.Text.RegularExpressions.Regex(@"(?<![A-Za-z0-9_.])Format\(\s*""([A-Za-z0-9._-]+)""", System.Text.RegularExpressions.RegexOptions.Compiled);
        var presetCall = new System.Text.RegularExpressions.Regex(@"Preset(?:Text|Format)\(\s*""([A-Za-z0-9._-]+)""", System.Text.RegularExpressions.RegexOptions.Compiled);
        var robotMessageCall = new System.Text.RegularExpressions.Regex(@"Robot(?:Text|Format)\(\s*""([A-Za-z0-9._-]+)""", System.Text.RegularExpressions.RegexOptions.Compiled);
        var countCall = new System.Text.RegularExpressions.Regex(@"(?:(?:LocalizationRuntime\.Current\?\.|_languageService\.)?(?<![A-Za-z0-9_])FormatCount)\(\s*""([A-Za-z0-9._-]+)""", System.Text.RegularExpressions.RegexOptions.Compiled);
        var workflowTextCall = new System.Text.RegularExpressions.Regex(@"WorkflowText\(\s*""([A-Za-z0-9._-]+)""", System.Text.RegularExpressions.RegexOptions.Compiled);
        var mantraDialogTextCall = new System.Text.RegularExpressions.Regex(@"DialogText\(\s*""([A-Za-z0-9._-]+)""", System.Text.RegularExpressions.RegexOptions.Compiled);
        var workflowPluralCall = new System.Text.RegularExpressions.Regex(@"Workflow(?:CountText|PluralFormat)\(\s*""([A-Za-z0-9._-]+)""", System.Text.RegularExpressions.RegexOptions.Compiled);
        var trelloMessageCall = new System.Text.RegularExpressions.Regex(@"Trello(Base)?Message\(\s*""([A-Za-z0-9._-]+)""", System.Text.RegularExpressions.RegexOptions.Compiled);
        var spreadsheetLocalMessageCall = new System.Text.RegularExpressions.Regex(@"(?<![A-Za-z0-9_.])Msg\(\s*""([A-Za-z0-9._-]+)""", System.Text.RegularExpressions.RegexOptions.Compiled);
        var spreadsheetCodeBehindMessageCall = new System.Text.RegularExpressions.Regex(@"SpreadsheetViewModel\.Msg\(\s*""(spreadsheetmsg\.[A-Za-z0-9._-]+)""", System.Text.RegularExpressions.RegexOptions.Compiled);
        var workflowViewTextCall = new System.Text.RegularExpressions.Regex(@"ViewText\(\s*""([A-Za-z0-9._-]+)""", System.Text.RegularExpressions.RegexOptions.Compiled);
        var miscUiTextCall = new System.Text.RegularExpressions.Regex(@"UiText\(\s*""(miscmsg\.[A-Za-z0-9._-]+)""", System.Text.RegularExpressions.RegexOptions.Compiled);
        var toolboxModuleKey = new System.Text.RegularExpressions.Regex(@"""(toolboxui\.module\.[A-Za-z0-9._-]+)""", System.Text.RegularExpressions.RegexOptions.Compiled);
        var forjaKey = new System.Text.RegularExpressions.Regex(@"""(workflowmsg\.forja\.[A-Za-z0-9._-]+)""", System.Text.RegularExpressions.RegexOptions.Compiled);
        var localizedCountCall = new System.Text.RegularExpressions.Regex(@"FormatCountLocalized\(\s*""([A-Za-z0-9._-]+)""", System.Text.RegularExpressions.RegexOptions.Compiled);

        foreach (var path in Directory.EnumerateFiles(source, "*.axaml", SearchOption.AllDirectories))
        {
            if (path.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                path.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;
            var text = File.ReadAllText(path);
            foreach (System.Text.RegularExpressions.Match match in locMarkup.Matches(text)) keys.Add(match.Groups[1].Value);
            foreach (System.Text.RegularExpressions.Match match in languageBinding.Matches(text)) keys.Add(match.Groups[1].Value);
        }
        foreach (var path in Directory.EnumerateFiles(source, "*.cs", SearchOption.AllDirectories))
        {
            if (path.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                path.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;
            var text = File.ReadAllText(path);
            foreach (System.Text.RegularExpressions.Match match in serviceCall.Matches(text))
            {
                var serviceKey = match.Groups[1].Value;
                if (!serviceKey.EndsWith(".", StringComparison.Ordinal)) keys.Add(serviceKey);
            }
            var helperPrefix = Path.GetFileName(path) switch
            {
                "MantraGandaViewModel.cs" => "mantragandamsg.",
                "MantraNamaViewModel.cs" => "mantranamamsg.",
                "PsdBucinViewModel.cs" => "psdbucinmsg.",
                _ => ""
            };
            foreach (System.Text.RegularExpressions.Match match in textHelperCall.Matches(text))
            {
                var helperKey = match.Groups[1].Value;
                keys.Add(helperPrefix.Length > 0 ? helperPrefix + helperKey : helperKey);
            }
            if (helperPrefix is "mantragandamsg." or "mantranamamsg.")
                foreach (System.Text.RegularExpressions.Match match in mantraFormatCall.Matches(text))
                    keys.Add(helperPrefix + match.Groups[1].Value);
            foreach (System.Text.RegularExpressions.Match match in countCall.Matches(text))
            {
                keys.Add($"{match.Groups[1].Value}.one");
                keys.Add($"{match.Groups[1].Value}.other");
            }
            foreach (System.Text.RegularExpressions.Match match in presetCall.Matches(text))
                keys.Add($"workflowpresetmsg.preset.{match.Groups[1].Value}");
            foreach (System.Text.RegularExpressions.Match match in robotMessageCall.Matches(text))
                keys.Add($"workflowpresetmsg.robot.{match.Groups[1].Value}");
            foreach (System.Text.RegularExpressions.Match match in workflowTextCall.Matches(text)) keys.Add(match.Groups[1].Value);
            foreach (System.Text.RegularExpressions.Match match in mantraDialogTextCall.Matches(text))
                keys.Add($"workflowops.dialog.{match.Groups[1].Value}");
            foreach (System.Text.RegularExpressions.Match match in spreadsheetLocalMessageCall.Matches(text))
                keys.Add($"spreadsheetmsg.{match.Groups[1].Value}");
            foreach (System.Text.RegularExpressions.Match match in spreadsheetCodeBehindMessageCall.Matches(text))
                keys.Add(match.Groups[1].Value);
            foreach (System.Text.RegularExpressions.Match match in workflowViewTextCall.Matches(text))
                keys.Add($"workflowops.view.{match.Groups[1].Value}");
            foreach (System.Text.RegularExpressions.Match match in miscUiTextCall.Matches(text))
                keys.Add(match.Groups[1].Value);
            foreach (System.Text.RegularExpressions.Match match in toolboxModuleKey.Matches(text))
                keys.Add(match.Groups[1].Value);
            foreach (System.Text.RegularExpressions.Match match in forjaKey.Matches(text))
                if (!string.Equals(match.Groups[1].Value, "workflowmsg.forja.statusTotal", StringComparison.Ordinal))
                    keys.Add(match.Groups[1].Value);
            foreach (System.Text.RegularExpressions.Match match in localizedCountCall.Matches(text))
            {
                keys.Add($"{match.Groups[1].Value}.one");
                keys.Add($"{match.Groups[1].Value}.other");
            }
            foreach (System.Text.RegularExpressions.Match match in workflowPluralCall.Matches(text))
            {
                keys.Add($"{match.Groups[1].Value}.one");
                keys.Add($"{match.Groups[1].Value}.other");
            }
            foreach (System.Text.RegularExpressions.Match match in trelloMessageCall.Matches(text))
            {
                var prefix = match.Groups[1].Success ? "trellobase" : "trellomsg";
                keys.Add($"{prefix}.{match.Groups[2].Value}");
            }
        }

        var missingEnglish = keys.Except(LocalizationRuntime.LoadMergedCatalogue("en-US").Keys, StringComparer.Ordinal).ToArray();
        var missingIndonesian = keys.Except(LocalizationRuntime.LoadMergedCatalogue("id-ID").Keys, StringComparer.Ordinal).ToArray();
        Assert.True(missingEnglish.Length == 0 && missingIndonesian.Length == 0,
            $"Missing localized UI keys: en-US=[{string.Join(", ", missingEnglish)}], id-ID=[{string.Join(", ", missingIndonesian)}]");
    }

    [AvaloniaFact]
    public async Task RemainingHardcodedUiCopyMovedToCatalogueAndSwitchesAtRuntime()
    {
        var service = new LanguageService(new FakeDatabase());
        LocalizationRuntime.SetCurrent(service);
        var expected = new (string Key, string Id, string En)[]
        {
            ("workflowmsg.batch.loadingMaster", "Memuat Master Browser…", "Loading Master Browser…"),
            ("workflowmsg.batch.loadingPhotoshop", "Memuat Photoshop Browser…", "Loading Photoshop Browser…"),
            ("workflowmsg.batch.copying", "Menyalin {0}…", "Copying {0}…"),
            ("workflowmsg.batch.placing", "Menempatkan {0}…", "Placing {0}…"),
            ("workflowops.status.static.00", "Siap. Buka file data atau tarik spreadsheet ke sini.", "Ready. Open a data file or drop a spreadsheet here."),
            ("dashboardmsg.folderLocker.title", "Folder Locker", "Folder Locker"),
            ("explorerview.batch.makeMaster", "BUAT MASTER", "MAKE MASTER"),
            ("islandui.focus.preset15", "15 mnt", "15m"),
            ("islandui.focus.preset25", "25 mnt", "25m"),
            ("islandui.focus.preset50", "50 mnt", "50m"),
            ("islandui.focus.preset15.accessibility", "Fokus 15 menit", "Focus 15 minutes"),
            ("islandui.focus.preset25.accessibility", "Fokus 25 menit", "Focus 25 minutes"),
            ("islandui.focus.preset50.accessibility", "Fokus 50 menit", "Focus 50 minutes"),
        };

        foreach (var (key, _) in expected.Select(x => (x.Key, (object?)null)))
        {
            Assert.True(LocalizationRuntime.LoadMergedCatalogue("id-ID").ContainsKey(key), $"id-ID missing {key}");
            Assert.True(LocalizationRuntime.LoadMergedCatalogue("en-US").ContainsKey(key), $"en-US missing {key}");
        }

        await service.SetLanguageAsync("id-ID");
        foreach (var (key, id, _) in expected) Assert.Equal(id, service[key]);

        await service.SetLanguageAsync("en-US");
        foreach (var (key, _, en) in expected) Assert.Equal(en, service[key]);

        await service.SetLanguageAsync("id-ID");
        Assert.Equal("Menyalin foto.png…", string.Format(service.CurrentLanguage, service["workflowmsg.batch.copying"], "foto.png"));
        await service.SetLanguageAsync("en-US");
        Assert.Equal("Copying photo.png…", string.Format(service.CurrentLanguage, service["workflowmsg.batch.copying"], "photo.png"));
    }

    [AvaloniaFact]
    public async Task DialogExplorerAndTrelloUiCopyIsInBothCatalogues()
    {
        var service = new LanguageService(new FakeDatabase());
        LocalizationRuntime.SetCurrent(service);
        var expected = new (string Key, string Id, string En)[]
        {
            ("islandui.position.topLeft", "Atas kiri", "Top left"),
            ("islandui.island.autoHideOn", "Sembunyi otomatis: AKTIF", "Auto hide: ON"),
            ("islandui.island.delay", "Tutup: {0}s", "Close: {0}s"),
            ("settingsradial.hint.swapOuter", "Geser item cincin luar ke item lain untuk menukar posisi. Esc untuk membatalkan.", "Drag an outer-ring item onto another to swap positions. Esc cancels."),
            ("explorermsg.dateGroup.earlierWeek", "Awal minggu ini", "Earlier this week"),
            ("explorermsg.newFolderDefault", "Folder Baru", "New Folder"),
            ("trello.pull.release", "Lepas untuk menyegarkan", "Release to refresh"),
            ("trellomsg.ctx.openDetail", "Buka Detail", "Open Details"),
            ("avatar.cue.scroll", "Gulir untuk melihat ↓", "Scroll to explore ↓"),
            ("comment.composer.write", "Tulis komentar", "Write a comment"),
            ("sheet.anchorGuard.more", " (dan {0} baris lain)", " (and {0} more rows)"),
            ("sheet.fill.allCols", "semua kolom", "all cols"),
            ("workflowpresetmsg.robot.pickPsdFolder", "Pilih folder template PSD", "Choose the PSD template folder"),
            ("mantractxmenu.cat.tableSelection", "Tabel & Seleksi", "Table & Selection"),
            ("mantractxmenu.item.GenderTransform", "L/P → Jenis Kelamin", "M/F → Gender"),
        };

        await service.SetLanguageAsync("id-ID");
        foreach (var (key, id, _) in expected) Assert.Equal(id, service[key]);

        await service.SetLanguageAsync("en-US");
        foreach (var (key, _, en) in expected) Assert.Equal(en, service[key]);

        await service.SetLanguageAsync("id-ID");
        Assert.Equal("Tutup: 3s", service.Format("islandui.island.delay", 3));
        Assert.Equal(" (dan 2 baris lain)", service.Format("sheet.anchorGuard.more", 2));
        await service.SetLanguageAsync("en-US");
        Assert.Equal("Close: 3s", service.Format("islandui.island.delay", 3));
        Assert.Equal(" (and 2 more rows)", service.Format("sheet.anchorGuard.more", 2));
    }
}

[Collection("Localization runtime")]
public sealed class MissingLocalizationKeyTests : LocalizationRuntimeTestBase
{
    [AvaloniaFact]
    public async Task UnknownKeyFallsBackAndIsRecordedWithoutShowingBracketDebugMarker()
    {
        var service = new LanguageService(new FakeDatabase());
        await service.SetLanguageAsync("id-ID");
        var value = service["some.module.not.yet.localized"];
        Assert.False(value.StartsWith("[[", StringComparison.Ordinal));
        Assert.Contains("some.module.not.yet.localized", service.MissingKeys);
    }
}

