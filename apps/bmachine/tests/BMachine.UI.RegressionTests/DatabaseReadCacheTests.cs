using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using BMachine.Core.Database;
using Xunit;

namespace BMachine.UI.RegressionTests;

public sealed class DatabaseReadCacheTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "bmachine-db-cache-" + Guid.NewGuid().ToString("N"));
    private readonly string _path;

    public DatabaseReadCacheTests()
    {
        Directory.CreateDirectory(_dir);
        _path = Path.Combine(_dir, "BMachine.db");
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }

    [Fact]
    public async Task RepeatedReadsUseCacheAndWritesUpdateIt()
    {
        var db = new DatabaseService(_path);
        await db.SetAsync("Perf.Key", "nilai-awal");

        Assert.Equal("nilai-awal", await db.GetAsync<string>("Perf.Key"));
        Assert.Equal("nilai-awal", await db.GetAsync<string>("Perf.Key"));

        await db.SetAsync("Perf.Key", "nilai-baru");
        Assert.Equal("nilai-baru", await db.GetAsync<string>("Perf.Key"));

        await db.DeleteAsync("Perf.Key");
        Assert.Null(await db.GetAsync<string>("Perf.Key"));
    }

    [Fact]
    public async Task PreloadKeysFillsCacheInOneQueryWithoutLosingMissingKeys()
    {
        var db = new DatabaseService(_path);
        await db.SetAsync("Perf.A", "satu");
        await db.SetAsync("Perf.B", "dua");

        var keys = new List<string> { "Perf.A", "Perf.B", "Perf.Missing" };
        await db.PreloadKeysAsync(keys);

        Assert.Equal("satu", await db.GetAsync<string>("Perf.A"));
        Assert.Equal("dua", await db.GetAsync<string>("Perf.B"));
        Assert.Null(await db.GetAsync<string>("Perf.Missing"));

        await db.SetAsync("Perf.Missing", "tiga");
        Assert.Equal("tiga", await db.GetAsync<string>("Perf.Missing"));
    }

    [Fact]
    public async Task SharedInstanceIsReusedForConfiguredAppDataRoot()
    {
        var first = DatabaseService.Shared;
        var second = DatabaseService.Shared;
        Assert.Same(first, second);
        await Task.CompletedTask;
    }
}