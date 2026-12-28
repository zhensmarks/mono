using System.Text.Json;
using Avalonia.Headless.XUnit;
using BMachine.UI.Models;
using BMachine.UI.Services;
using BMachine.UI.ViewModels;
using Xunit;

namespace BMachine.UI.RegressionTests;

public sealed class WorkspacePresetTests
{
    [Fact]
    public async Task NamedDefaultPresetRoundTripsOnlyAllowlistedBooleans()
    {
        var db = new FakeDatabase();
        await db.SetAsync("Trello.Token", "private-token");
        await db.SetAsync("Update.LocalPath", "private-path");
        var preset = new WorkspacePreset(false, true, false, true, false, true, false);
        await new WorkspacePresetService(db).SaveAsync(preset);
        Assert.Equal(preset, await new WorkspacePresetService(db).RestoreAsync());
        var json = await db.GetAsync<string>(WorkspacePresetService.SettingKey);
        using var document = JsonDocument.Parse(json!);
        Assert.Equal(1, document.RootElement.GetProperty("version").GetInt32());
        Assert.Equal("Default", document.RootElement.GetProperty("name").GetString());
        Assert.Equal(7, document.RootElement.GetProperty("visibility").EnumerateObject().Count());
        Assert.DoesNotContain("private", json!);
        Assert.Equal("private-token", await db.GetAsync<string>("Trello.Token"));
        Assert.Equal("private-path", await db.GetAsync<string>("Update.LocalPath"));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("{\"version\":2,\"name\":\"Default\",\"visibility\":{\"Batch\":true,\"Locker\":true,\"Point\":true,\"Explorer\":true,\"Master\":true,\"Doc\":true,\"Tone\":true}}")]
    [InlineData("{\"version\":1,\"name\":\"Default\",\"visibility\":{\"Batch\":\"true\",\"Locker\":true,\"Point\":true,\"Explorer\":true,\"Master\":true,\"Doc\":true,\"Tone\":true}}")]
    [InlineData("{\"version\":1,\"name\":\"Default\",\"visibility\":{\"Batch\":true}}")]
    [InlineData("{\"version\":1,\"name\":\"Default\",\"visibility\":{\"Batch\":true,\"Locker\":true,\"Point\":true,\"Explorer\":true,\"Master\":true,\"Doc\":true,\"Tone\":true,\"Token\":true}}")]
    [InlineData("{\"version\":1,\"name\":\"Default\",\"visibility\":{\"Batch\":true,\"Locker\":true,\"Point\":true,\"Explorer\":true,\"Master\":true,\"Doc\":true,\"Tone\":true},\"path\":\"private\"}")]
    public async Task InvalidSchemasAreRejectedWithoutChangingStoredJson(string json)
    {
        var db = new FakeDatabase();
        await db.SetAsync(WorkspacePresetService.SettingKey, json);
        Assert.Null(await new WorkspacePresetService(db).RestoreAsync());
        Assert.Equal(json, await db.GetAsync<string>(WorkspacePresetService.SettingKey));
    }

    [AvaloniaFact]
    public async Task SettingsSaveRestoreAndResetPersistVisibilityWithoutOverwritingSavedPreset()
    {
        var db = new FakeDatabase();
        var vm = new SettingsViewModel(db, () => { });
        await vm.InitializationTask;
        vm.IsBatchVisible = false;
        vm.IsToneTabEnabled = false;
        vm.IsPointVisible = false;
        await vm.SaveWorkspacePresetCommand.ExecuteAsync(null);
        await vm.ResetWorkspaceCommand.ExecuteAsync(null);
        Assert.True(vm.IsBatchVisible && vm.IsToneTabEnabled && vm.IsPointVisible);
        Assert.Equal("True", await db.GetAsync<string>("Settings.Panel.Tone"));
        var reopened = new SettingsViewModel(db, () => { });
        await reopened.InitializationTask;
        await reopened.RestoreWorkspacePresetCommand.ExecuteAsync(null);
        Assert.False(reopened.IsBatchVisible || reopened.IsToneTabEnabled || reopened.IsPointVisible);
        Assert.True(reopened.IsFolderLockVisible && reopened.IsOutputExplorerVisible && reopened.IsMasterTabEnabled && reopened.IsDocTabEnabled);
        Assert.Equal("False", await db.GetAsync<string>("Settings.Dash.Batch"));
        Assert.Equal("False", await db.GetAsync<string>("Settings.Dash.Point"));
        Assert.Equal("False", await db.GetAsync<string>("Settings.Panel.Tone"));
    }

    [Fact]
    public async Task SaveAwaitsDatabaseCompletion()
    {
        var database = new DelayedDatabase();
        var save = new WorkspacePresetService(database).SaveAsync(WorkspacePreset.Default);
        Assert.False(save.IsCompleted);
        database.Release.SetResult();
        await save;
        Assert.Equal(WorkspacePreset.Default, await new WorkspacePresetService(database).RestoreAsync());
    }

    private sealed class DelayedDatabase : BMachine.SDK.IDatabase
    {
        private readonly FakeDatabase _inner = new();
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public string DatabasePath => _inner.DatabasePath;
        public Task<T?> GetAsync<T>(string key) where T : class => _inner.GetAsync<T>(key);
        public async Task SetAsync<T>(string key, T value) where T : class
        {
            await Release.Task;
            await _inner.SetAsync(key, value);
        }
        public Task DeleteAsync(string key) => _inner.DeleteAsync(key);
        public Task<IEnumerable<T>> QueryAsync<T>(Func<T, bool> predicate) where T : class => _inner.QueryAsync(predicate);
    }

    [AvaloniaFact]
    public async Task MissingOrInvalidPresetLeavesCurrentWorkspaceUntouched()
    {
        var db = new FakeDatabase();
        var vm = new SettingsViewModel(db, () => { });
        await vm.InitializationTask;
        vm.IsDocTabEnabled = false;
        await vm.RestoreWorkspacePresetCommand.ExecuteAsync(null);
        Assert.False(vm.IsDocTabEnabled);
        await db.SetAsync(WorkspacePresetService.SettingKey, "{}");
        await vm.RestoreWorkspacePresetCommand.ExecuteAsync(null);
        Assert.False(vm.IsDocTabEnabled);
        Assert.Contains("invalid", vm.StatusMessage);
    }
}
