using BMachine.SDK;
using BMachine.UI.Services;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class SakugaPersistenceTests
{
    [Fact]
    public async Task FailedPersistenceCannotGrantEntitlement()
    {
        var db = new FailingDatabase();
        var entitlement = new SakugaEntitlementService(db, () => TestLicensedSakuga.MachineId);
        Assert.False(entitlement.IsLicensed);
        Assert.False(await entitlement.RevalidateAsync());
        Assert.False(await entitlement.ActivateAsync("anything"));
        Assert.Equal(0, db.WriteAttempts);
        await Assert.ThrowsAsync<IOException>(() => entitlement.ActivateAsync(TestLicensedSakuga.Token));
        Assert.Equal(1, db.WriteAttempts);
        Assert.False(entitlement.IsLicensed);
        Assert.False(await entitlement.RevalidateAsync());
        Assert.Null(await db.GetAsync<string>(SakugaEntitlementService.LicenseKey));
        Assert.Null(await db.GetAsync<string>("License.Sakuga"));
        Assert.Null(await db.GetAsync<string>("License.Sakuga.Code"));
        Assert.Null(await db.GetAsync<string>("License.Sakuga.Kind"));
    }

    [Fact]
    public async Task SuccessfulRetryPersistsSignedProofAndReadFailureRevokesCachedEntitlement()
    {
        var db = new FailingDatabase { Fail = false };
        var entitlement = await TestLicensedSakuga.CreateEntitlementAsync(db);
        Assert.Equal(TestLicensedSakuga.Token, await db.GetAsync<string>(SakugaEntitlementService.LicenseKey));
        var restarted = new SakugaEntitlementService(db, () => TestLicensedSakuga.MachineId);
        Assert.True(await restarted.RevalidateAsync());
        db.FailReads = true;
        Assert.False(await restarted.RevalidateAsync());
        Assert.False(restarted.IsLicensed);
        db.FailReads = false;
        Assert.True(await restarted.RevalidateAsync());
    }

    private sealed class FailingDatabase : IDatabase
    {
        private readonly FakeDatabase _inner = new();
        public bool Fail = true;
        public bool FailReads;
        public int WriteAttempts;
        public string DatabasePath => ":memory:";
        public Task<T?> GetAsync<T>(string key) where T : class
        {
            if (FailReads) throw new IOException("TEST read failure");
            return _inner.GetAsync<T>(key);
        }
        public Task SetAsync<T>(string key, T value) where T : class
        {
            WriteAttempts++;
            if (Fail) throw new IOException("TEST persistence failure");
            return _inner.SetAsync(key, value);
        }
        public Task DeleteAsync(string key) => _inner.DeleteAsync(key);
        public Task<IEnumerable<T>> QueryAsync<T>(Func<T, bool> predicate) where T : class => _inner.QueryAsync(predicate);
    }
}
