using System.Collections.ObjectModel;
using System.Reflection;
using BMachine.Core.Diagnostics;
using BMachine.UI.Services;
using BMachine.UI.ViewModels;
using CommunityToolkit.Mvvm.Messaging;
using Xunit;
using Xunit.Abstractions;

namespace BMachine.UI.RegressionTests;

[Collection("FailureLogging")]
public sealed class FailureLoggingFaultInvariantTests : IDisposable
{
    private readonly string? _previousRoot = Environment.GetEnvironmentVariable("BMACHINE_APPDATA_ROOT");
    private readonly string _root = Path.Combine(Environment.GetEnvironmentVariable("BMACHINE_K3_TEST_ROOT") ?? Path.Combine(AppContext.BaseDirectory, "k3-disposable-tests"), "k3-fault-" + Guid.NewGuid().ToString("N"));
    private readonly TextWriter _previousError = Console.Error;
    private readonly StringWriter _error = new();
    private readonly ITestOutputHelper _output;
    private string LogPath => Path.Combine(_root, "BMachine", ".logs", "debug.log");

    public FailureLoggingFaultInvariantTests(ITestOutputHelper output)
    {
        _output = output;
        Directory.CreateDirectory(_root);
        Environment.SetEnvironmentVariable("BMACHINE_APPDATA_ROOT", _root);
        Console.SetError(_error);
    }

    [Fact]
    public async Task CorruptWorkspacePresetKeepsNullFallbackAndWritesWarning()
    {
        var database = new FakeDatabase();
        await database.SetAsync(WorkspacePresetService.SettingKey, "{");
        Assert.Null(await new WorkspacePresetService(database).RestoreAsync());
        Assert.Contains("[WARNING] WorkspacePresetService.RestoreAsync: JsonReaderException", File.ReadAllText(LogPath));
    }

    [Fact]
    public async Task ShortcutMessengerDoesNotWaitForPersistenceAndFaultIsObserved()
    {
        var database = new DelayedShortcutDatabase();
        var vm = new SettingsViewModel();
        typeof(SettingsViewModel).GetField("_database", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(vm, database);
        typeof(SettingsViewModel).GetField("_logService", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(vm, new RecordingLogger());
        var recipient = new FlagRecipient();
        CommunityToolkit.Mvvm.Messaging.WeakReferenceMessenger.Default.RegisterAll(recipient);
        try
        {
            typeof(SettingsViewModel).GetMethod("SaveShortcutConfig", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(vm, null);
            Assert.True(recipient.Sent);
            Assert.False(database.SaveTask.IsCompleted);
            database.Fail(new IOException("PRIVATE_PATH"));
            await database.SaveTask.ContinueWith(_ => { });
            var deadline = DateTime.UtcNow.AddSeconds(3);
            while (!File.Exists(LogPath) && DateTime.UtcNow < deadline) await Task.Delay(10);
            Assert.Contains("[ERROR] SettingsViewModel.SaveShortcutConfig: IOException", File.ReadAllText(LogPath));
            Assert.DoesNotContain("PRIVATE_PATH", File.ReadAllText(LogPath));
        }
        finally
        {
            CommunityToolkit.Mvvm.Messaging.WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    public sealed class FlagRecipient : CommunityToolkit.Mvvm.Messaging.IRecipient<BMachine.UI.Messages.UpdateTriggerConfigMessage>
    {
        public bool Sent;
        public void Receive(BMachine.UI.Messages.UpdateTriggerConfigMessage message) => Sent = true;
    }

    private sealed class DelayedShortcutDatabase : BMachine.SDK.IDatabase
    {
        private readonly TaskCompletionSource _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task SaveTask => _completion.Task;
        public void Fail(Exception exception) => _completion.SetException(exception);
        public string DatabasePath => ":memory:";
        public Task<T?> GetAsync<T>(string key) where T : class => Task.FromResult<T?>(null);
        public Task SetAsync<T>(string key, T value) where T : class => _completion.Task;
        public Task DeleteAsync(string key) => Task.CompletedTask;
        public Task<IEnumerable<T>> QueryAsync<T>(Func<T, bool> predicate) where T : class => Task.FromResult(Enumerable.Empty<T>());
    }

    [Fact]
    public async Task FailedCopyWorkerPreservesFailedStatusAndWritesDiagnostic()
    {
        var source = Path.Combine(_root, "missing-source.txt");
        var destination = Path.Combine(_root, "output.txt");
        var manager = new FileOperationManager();
        manager.CopyFileBackground(source, destination);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            var task = manager.ActiveTasks.FirstOrDefault();
            if (task?.IsFailed == true)
            {
                Assert.Equal("Failed", task.Status);
                Assert.False(task.IsCompleted);
                Assert.False(task.IsCancelled);
                Assert.Contains("Source file not found", task.ErrorMessage);
                var logDeadline = DateTime.UtcNow.AddSeconds(3);
                while (!File.Exists(LogPath) && DateTime.UtcNow < logDeadline) await Task.Delay(10);
                Assert.Contains("[ERROR] FileOperationManager.ProcessQueue: FileNotFoundException", File.ReadAllText(LogPath));
                Assert.False(File.Exists(destination));
                return;
            }
            await Task.Delay(20);
        }
        Assert.Fail("FileOperationManager did not publish the worker failure before timeout.");
    }

    [Fact]
    public void SingleProcessFixtureHasIndependentInvocationTraceAndValidRecords()
    {
        const int count = 64;
        var started = Enumerable.Range(1, count).Select(i => $"Op{i:D6}").ToArray();
        var returned = new List<string>(count);
        var throws = 0;
        var baselineResult = Enumerable.Range(1, count).Sum(i => i * 3);
        var candidateResult = 0;

        foreach (var operation in started)
        {
            try
            {
                var value = int.Parse(operation.AsSpan(2)) * 3;
                FailureDiagnostics.TryWrite("ERROR", "K3Fixture", operation, new InvalidOperationException("private payload"));
                candidateResult += value;
            }
            catch { throws++; }
            finally { returned.Add(operation); }
        }

        var durableBytes = File.ReadAllBytes(LogPath);
        var durableText = System.Text.Encoding.UTF8.GetString(durableBytes);
        var durableLines = durableText.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        var stderrBytes = System.Text.Encoding.UTF8.GetBytes(_error.ToString());
        var stderrLines = _error.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        var grammar = new System.Text.RegularExpressions.Regex(@"^\[(ERROR|WARNING)\] K3Fixture\.(Op[0-9]{6}): InvalidOperationException$");
        var durableMalformed = durableLines.Count(line => !grammar.IsMatch(line));
        var stderrMalformed = stderrLines.Count(line => !grammar.IsMatch(line));
        var durableIds = durableLines.Select(line => grammar.Match(line)).Where(match => match.Success)
            .Select(match => match.Groups[2].Value).ToArray();
        var stderrIds = stderrLines.Select(line => grammar.Match(line)).Where(match => match.Success)
            .Select(match => match.Groups[2].Value).ToArray();
        var durableDuplicate = durableIds.GroupBy(id => id).Where(group => group.Count() > 1).Select(group => group.Key).ToArray();
        var stderrDuplicate = stderrIds.GroupBy(id => id).Where(group => group.Count() > 1).Select(group => group.Key).ToArray();
        var observed = durableIds.Concat(stderrIds).ToHashSet(StringComparer.Ordinal);
        var orphan = observed.Except(started, StringComparer.Ordinal).ToArray();
        var missing = started.Where(id => !observed.Contains(id)).ToArray();
        var dualSink = durableIds.Intersect(stderrIds, StringComparer.Ordinal).OrderBy(id => id, StringComparer.Ordinal).ToArray();
        var durableCompleteNewline = durableBytes.Length > 0 && durableBytes[^1] == (byte)'\n';
        var stderrCompleteNewline = stderrBytes.Length == 0 || stderrBytes[^1] == (byte)'\n';
        var malformed = durableMalformed + stderrMalformed;

        Assert.Equal(count, started.Length);
        Assert.Equal(count, returned.Count);
        Assert.Equal(started, returned);
        Assert.Equal(0, throws);
        Assert.Equal(baselineResult, candidateResult);
        Assert.True(durableCompleteNewline);
        Assert.True(stderrCompleteNewline);
        Assert.Equal(0, malformed);
        Assert.Empty(durableDuplicate);
        Assert.Empty(stderrDuplicate);
        Assert.Empty(orphan);

        // Delivery is measured, not promoted to a reliability pass for this best-effort sink.
        _output.WriteLine($"delivery_status=characterization-only started={started.Length} returned={returned.Count} durable={durableIds.Length} stderr={stderrIds.Length} dual_sink={dualSink.Length} observed_union={observed.Count} missing={missing.Length} missing_ids={string.Join(',', missing)} malformed={malformed} durable_duplicate={durableDuplicate.Length} stderr_duplicate={stderrDuplicate.Length} orphan={orphan.Length} durable_trailing_newline={durableCompleteNewline} stderr_trailing_newline={stderrCompleteNewline}");
    }

    [Theory]
    [InlineData(typeof(SettingsViewModel))]
    [InlineData(typeof(OutputExplorerViewModel))]
    [InlineData(typeof(ExplorerWindowViewModel))]
    [InlineData(typeof(SpreadsheetViewModel))]
    public void ApprovedTrailingLoggerIsOptionalAndSourceCompatible(Type type)
    {
        var constructors = type.GetConstructors();
        Assert.Contains(constructors, c => c.GetParameters().LastOrDefault() is { } p && p.ParameterType == typeof(IProcessLogService) && p.IsOptional);
    }

    [Fact]
    public void ThrowingLoggerStillWritesDurableWithoutRecursion()
    {
        var logger = new RecordingLogger { Throw = true };
        FailureLog.TryWrite(logger, "ERROR", "K3Fixture", "Save", new InvalidOperationException("secret-token\nprivate-path"));
        Assert.Equal(1, logger.Calls);
        Assert.Equal("[ERROR] K3Fixture.Save: InvalidOperationException" + Environment.NewLine, File.ReadAllText(LogPath));
    }

    [Fact]
    public async Task RealProcessLoggerWithoutManualPumpKeepsSynchronousShortcutCatchAndDurableFault()
    {
        var logger = new ProcessLogService();
        var timer = (System.Threading.Timer)typeof(ProcessLogService)
            .GetField("_timer", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(logger)!;
        var vm = new SettingsViewModel();
        typeof(SettingsViewModel).GetField("_database", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(vm, new SynchronousShortcutDatabase());
        typeof(SettingsViewModel).GetField("_logService", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(vm, logger);
        var recipient = new FlagRecipient();
        CommunityToolkit.Mvvm.Messaging.WeakReferenceMessenger.Default.RegisterAll(recipient);
        try
        {
            var invoke = typeof(SettingsViewModel).GetMethod("SaveShortcutConfig", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var escaped = Record.Exception(() => invoke.Invoke(vm, null));
            Assert.Null(escaped);
            Assert.False(recipient.Sent); // Existing synchronous-throw path does not reach messenger.Send.
            Assert.Contains("[ERROR] SettingsViewModel.SaveShortcutConfig: IOException", File.ReadAllText(LogPath));
            // No Dispatcher jobs are pumped; only synchronous no-throw + durable output are asserted.
        }
        finally
        {
            CommunityToolkit.Mvvm.Messaging.WeakReferenceMessenger.Default.UnregisterAll(recipient);
            await timer.DisposeAsync();
        }
    }

    private sealed class SynchronousShortcutDatabase : BMachine.SDK.IDatabase
    {
        public string DatabasePath => ":memory:";
        public Task<T?> GetAsync<T>(string key) where T : class => Task.FromResult<T?>(null);
        public Task SetAsync<T>(string key, T value) where T : class => throw new IOException("PRIVATE_PATH");
        public Task DeleteAsync(string key) => Task.CompletedTask;
        public Task<IEnumerable<T>> QueryAsync<T>(Func<T, bool> predicate) where T : class => Task.FromResult(Enumerable.Empty<T>());
    }

    [Fact]
    public void LoggerReceivesSameSafeRecordAsDurable()
    {
        var logger = new RecordingLogger();
        FailureLog.TryWrite(logger, "ERROR", "K3Fixture", "Save", new InvalidOperationException("secret"));
        Assert.Equal(logger.Record + Environment.NewLine, File.ReadAllText(LogPath));
    }

    [Fact]
    public void UnwritableLogPathFallsBackToStderrOnce()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
        Directory.CreateDirectory(LogPath);
        FailureDiagnostics.TryWrite("ERROR", "K3Fixture", "Save", new InvalidOperationException());
        Assert.Equal("[ERROR] K3Fixture.Save: InvalidOperationException" + Environment.NewLine, _error.ToString());
    }

    [Fact]
    public async Task FailedDurableAndStderrNeverThrowOnBackgroundThread()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
        Directory.CreateDirectory(LogPath);
        Console.SetError(new ThrowingWriter());
        await Task.Run(() => FailureLog.TryWrite(new RecordingLogger { Throw = true }, "ERROR", "K3Fixture", "Save", new InvalidOperationException()));
    }

    internal sealed class RecordingLogger : IProcessLogService
    {
        public bool Throw;
        public int Calls;
        public string? Record;
        public ObservableCollection<string> Logs => throw new Exception("Forbidden collection access");
        public void AddLog(string log) { Calls++; Record = log; if (Throw) throw new Exception("Sink failed"); }
        public void Clear() => throw new Exception("Forbidden clear");
        public void Flush() => throw new Exception("Forbidden flush");
    }

    private sealed class ThrowingWriter : TextWriter
    {
        public override System.Text.Encoding Encoding => System.Text.Encoding.UTF8;
        public override void WriteLine(string? value) => throw new IOException("stderr failed");
    }

    public void Dispose()
    {
        Console.SetError(_previousError);
        Environment.SetEnvironmentVariable("BMACHINE_APPDATA_ROOT", _previousRoot);
        var evidenceRoot = Environment.GetEnvironmentVariable("BMACHINE_K3_EVIDENCE_ROOT");
        if (!string.IsNullOrEmpty(evidenceRoot) && File.Exists(LogPath))
        {
            Directory.CreateDirectory(evidenceRoot);
            File.Copy(LogPath, Path.Combine(evidenceRoot, $"debug-{Guid.NewGuid():N}.log"));
        }
        Directory.Delete(_root, true);
    }
}
