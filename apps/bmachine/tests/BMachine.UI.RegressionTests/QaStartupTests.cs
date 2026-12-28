using BMachine.UI.Services;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class QaStartupTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ExplicitFlagWithoutIsolationIsRejected(string? root)
    {
        Assert.Throws<InvalidOperationException>(() => QaStartupOptions.Parse(new[] { "--qa-settings-appearance" }, root));
    }

    public static IEnumerable<object[]> DailyRootAliases()
    {
        var daily = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        yield return new object[] { daily };
        yield return new object[] { daily.ToUpperInvariant() + Path.DirectorySeparatorChar };
        yield return new object[] { daily.Replace('\\', '/') + "/./" };
        yield return new object[] { Path.Combine(daily, "qa-placeholder", "..") };
        yield return new object[] { Path.GetRelativePath(Environment.CurrentDirectory, daily) };
        yield return new object[] { Path.Combine(daily, "BMachine") };
        yield return new object[] { Path.Combine(daily, "BMachine", "qa") };
    }

    [Theory]
    [MemberData(nameof(DailyRootAliases))]
    public void DailyAppDataAliasesAreRejected(string root)
    {
        Assert.Throws<InvalidOperationException>(() => QaStartupOptions.Parse(new[] { "--qa-settings-appearance" }, root));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("isolated-root")]
    public void ProductionWithoutFlagIsUnchanged(string? root)
    {
        var options = QaStartupOptions.Parse(Array.Empty<string>(), root);
        Assert.False(options.IsEnabled);
        Assert.True(options.ShowActivated);
        Assert.True(options.AllowExternalIntegrations);
        Assert.True(options.CheckForUpdates);
    }

    [Theory]
    [InlineData("isolated-root")]
    [InlineData("./scratch/../isolated-root")]
    [InlineData("C:isolated-root")]
    [InlineData("/isolated-root")]
    [InlineData("C:/scratch/CON")]
    [InlineData("C:/scratch/NUL.txt")]
    [InlineData("C:/scratch/qa. ")]
    [InlineData("C:/scratch/QA~1")]
    [InlineData("C:/scratch/qa:stream")]
    [InlineData("C:/scratch/qa\0")]
    [InlineData("//?/C:/scratch/qa")]
    [InlineData("//server/share/qa")]
    public void AmbiguousOrInvalidRootsAreRejected(string root)
    {
        Assert.Throws<InvalidOperationException>(() => QaStartupOptions.Parse(new[] { "--qa-settings-appearance" }, root));
    }

    [Fact]
    public void DailyDataDriveRootIsRejected()
    {
        var daily = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var driveRoot = Path.GetPathRoot(daily)!;
        Assert.Throws<InvalidOperationException>(() => QaStartupOptions.Parse(new[] { "--qa-settings-appearance" }, driveRoot));
    }

    [Fact]
    public void RelativeDailyRootIsRejected()
    {
        // The test process may live on another drive; use a same-drive base
        // without mutating the process-global working directory.
        var daily = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var relative = Path.GetRelativePath(Path.GetDirectoryName(daily)!, daily);
        Assert.False(Path.IsPathFullyQualified(relative));
        Assert.Throws<InvalidOperationException>(() => QaStartupOptions.Parse(new[] { "--qa-settings-appearance" }, relative));
    }

    [Fact]
    public void ProductionDoesNotValidateQaRoot()
    {
        var daily = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        foreach (var root in new[] { daily, "C:ambiguous", "invalid\0root" })
            Assert.Same(QaStartupOptions.Production, QaStartupOptions.Parse(null, root));
    }

    [Fact]
    public void ExplicitIsolatedQaDisablesActivationUpdatesAndIntegrations()
    {
        var scratch = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "hermes", "profiles", "lead", "cache", "scratch", "qa-isolation-fix");
        var options = QaStartupOptions.Parse(new[] { "--qa-settings-appearance" }, Path.Combine(scratch, "unused", ".."));
        Assert.True(options.IsEnabled);
        Assert.False(options.ShowActivated);
        Assert.False(options.AllowExternalIntegrations);
        Assert.False(options.CheckForUpdates);
    }

    [Theory]
    [InlineData(0u, 0u)]
    [InlineData(0x10CF0000u, 0x00040100u)]
    [InlineData(0xFFFFFFFFu, 0xFFFFFFFFu)]
    public void QaWindowStylesPreventOsForegroundHandoffWithoutRemovingOtherStyles(uint style, uint exStyle)
    {
        var scratch = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "hermes", "profiles", "lead", "cache", "scratch", "qa-noactivate-tests");
        var options = QaStartupOptions.Parse(new[] { "--qa-settings-appearance" }, scratch);
        var actual = options.GetWindowStyles(style, exStyle);
        Assert.Equal(style, actual.style);
        Assert.Equal(exStyle | 0x08000000u, actual.exStyle); // WS_EX_NOACTIVATE
        Assert.Equal((style, exStyle), QaStartupOptions.Production.GetWindowStyles(style, exStyle));
    }

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public void QaWindowPolicyKeepsWindowVisibleAndProductionPolicyLeavesActivationUnchanged()
    {
        var scratch = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "hermes", "profiles", "lead", "cache", "scratch", "qa-noactivate-tests");
        var options = QaStartupOptions.Parse(new[] { "--qa-settings-appearance" }, scratch);
        var qaWindow = new Avalonia.Controls.Window();
        options.ConfigureWindow(qaWindow);
        Assert.False(qaWindow.ShowActivated);
        qaWindow.Show();
        Assert.True(qaWindow.IsVisible);
        Assert.Equal(Avalonia.Controls.WindowState.Normal, qaWindow.WindowState);
        qaWindow.Close();

        var productionWindow = new Avalonia.Controls.Window();
        QaStartupOptions.Production.ConfigureWindow(productionWindow);
        Assert.True(productionWindow.ShowActivated);
        productionWindow.ShowActivated = false;
        QaStartupOptions.Production.ConfigureWindow(productionWindow);
        Assert.False(productionWindow.ShowActivated);
        productionWindow.Close();
    }

    [Fact]
    public void StartupAppliesQaWindowPolicyBeforeSplashAndMainShow()
    {
        var app = Source("BMachine.App/App.axaml.cs");
        Assert.True(app.IndexOf("_qaOptions.ConfigureWindow(splashWindow);", StringComparison.Ordinal) >= 0);
        Assert.True(app.IndexOf("_qaOptions.ConfigureWindow(splashWindow);", StringComparison.Ordinal) <
                    app.IndexOf("splashWindow.Show();", StringComparison.Ordinal));
        var startup = app[app.IndexOf("private async Task InitializeAppAsync", StringComparison.Ordinal)..];
        Assert.True(startup.IndexOf("_qaOptions.ConfigureWindow(mainWindow);", StringComparison.Ordinal) >= 0);
        Assert.True(startup.IndexOf("_qaOptions.ConfigureWindow(mainWindow);", StringComparison.Ordinal) <
                    startup.IndexOf("mainWindow.Show();", StringComparison.Ordinal));
    }

    private static string Source(string path)
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current != null && !File.Exists(Path.Combine(current.FullName, "WORKSPACES.md"))) current = current.Parent;
        Assert.NotNull(current);
        return File.ReadAllText(Path.Combine(current!.FullName, "apps/bmachine/src", path));
    }

    [Fact]
    public void StartupWiresQaWithoutProductionFallbackOrHooks()
    {
        var app = Source("BMachine.App/App.axaml.cs");
        Assert.Contains("QaStartupOptions.Parse", app);
        Assert.Contains("ShowActivated = _qaOptions.ShowActivated", app);
        Assert.Contains("if (_qaOptions.IsEnabled) throw;", app);
        Assert.Contains("if (_qaOptions.AllowExternalIntegrations)", app);
        Assert.Contains("await mainVm.OpenQaSettingsAppearanceAsync()", app);
        var vm = Source("BMachine.App/ViewModels/MainWindowViewModel.cs");
        Assert.Contains("if (_qaOptions.CheckForUpdates) CheckForUpdatesBackground();", vm);
        Assert.Contains("if (!_qaOptions.AllowExternalIntegrations) return;", vm);
        Assert.Contains("if (!_qaOptions.IsEnabled) return;", vm);
        Assert.Contains("await _cachedSettingsVM!.InitializationTask", vm);
        Assert.Contains("_cachedSettingsVM.SelectedMenuIndex = 1", vm);
        var qaStart = vm.IndexOf("public async Task OpenQaSettingsAppearanceAsync()", StringComparison.Ordinal);
        Assert.True(qaStart >= 0);
        var qaEnd = vm.IndexOf("public void NavigateToEditingList()", qaStart, StringComparison.Ordinal);
        Assert.True(qaEnd > qaStart);
        var qaMethod = vm[qaStart..qaEnd];
        var guard = qaMethod.IndexOf("if (!_qaOptions.IsEnabled) return;", StringComparison.Ordinal);
        var normalized = qaMethod.IndexOf("_cachedSettingsVM.ApplicationStyle = ApplicationAppearance.Normalize(", StringComparison.Ordinal);
        var overrideRead = qaMethod.IndexOf("Environment.GetEnvironmentVariable(\"BMACHINE_QA_STYLE\") ?? \"Sakuga\"", StringComparison.Ordinal);
        Assert.True(guard >= 0 && normalized > guard && overrideRead > normalized);
        Assert.Contains("await _cachedSettingsVM.ApplicationStyleChangeTask;", qaMethod);
        Assert.Contains("if (!_qaOptions.IsEnabled) NavigateToDashboard();", vm);
        Assert.Contains("if (!allowExternalIntegrations)", Source("BMachine.UI/Services/Bootstrapper.cs"));
        Assert.Contains("if (qaOptions.AllowExternalIntegrations) _bug.ReportCrash", Source("BMachine.App/Program.cs"));
    }

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public async Task SettingsQaLoadsAppearanceButNotVaultPathsPluginsOrTrello()
    {
        var database = new RecordingDatabase();
        var vm = new BMachine.UI.ViewModels.SettingsViewModel(database, () => { }, allowExternalIntegrations: false);
        await vm.InitializationTask;
        Assert.DoesNotContain(database.Reads, key => key.StartsWith("Trello.") || key.StartsWith("Google.") || key.StartsWith("Configs.Master."));
        Assert.Null(vm.PathSettingsVM);
        Assert.Null(vm.ExplorerSettingsVM);
    }

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public async Task SettingsProductionStillLoadsIntegrationsByDefault()
    {
        var database = new RecordingDatabase();
        var vm = new BMachine.UI.ViewModels.SettingsViewModel(database, () => { });
        await vm.InitializationTask;
        Assert.Contains("Trello.ApiKey", database.Reads);
        Assert.Contains("Google.CredsPath", database.Reads);
        Assert.NotNull(vm.PathSettingsVM);
        Assert.NotNull(vm.ExplorerSettingsVM);
    }

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public async Task QaBootstrapDoesNotPreloadCredentialsOrLoadPlugins()
    {
        var database = new RecordingDatabase();
        var status = new List<string>();
        await new Bootstrapper(database).InitializeAsync(status: new StatusRecorder(status), allowExternalIntegrations: false);
        Assert.DoesNotContain(database.Reads, key => key.StartsWith("Trello.") || key.StartsWith("Google."));
        Assert.DoesNotContain(status, text => text.Contains("Plugin") || text.Contains("Layanan tersambung"));
    }

    private sealed class StatusRecorder(List<string> statuses) : IProgress<string>
    {
        public void Report(string value) => statuses.Add(value);
    }

    private sealed class RecordingDatabase : BMachine.SDK.IDatabase
    {
        public List<string> Reads { get; } = new();
        public Task<T?> GetAsync<T>(string key) where T : class { Reads.Add(key); return Task.FromResult<T?>(null); }
        public Task SetAsync<T>(string key, T value) where T : class => Task.CompletedTask;
        public Task DeleteAsync(string key) => Task.CompletedTask;
        public Task<IEnumerable<T>> QueryAsync<T>(Func<T, bool> predicate) where T : class => Task.FromResult(Enumerable.Empty<T>());
        public string DatabasePath => "";
    }

    [Theory]
    [InlineData("--QA-settings-appearance")]
    [InlineData("--qa-settings-appearance=true")]
    public void OnlyExactFlagEnablesQa(string argument)
    {
        Assert.False(QaStartupOptions.Parse(new[] { argument }, "isolated-root").IsEnabled);
    }
}
