using BMachine.SDK;
using BMachine.UI.Services;
using Xunit;
namespace BMachine.UI.RegressionTests;
public class SakugaPersistenceTests
{
    [Fact]
    public async Task FailedCommitDoesNotGrantEntitlementAndMissingIdentityDoesNotEraseProof()
    {
        var db=new FailingDatabase(); var e=new SakugaEntitlementService(db,()=>"AAAAAAAA-1111-2222-3333-444444444444","test-secret-jangan-dipakai-rilis");
        Assert.False(await e.ActivateAsync("SAKUGA-9QPJ-ZZTG-Z9EG")); Assert.False(e.IsLicensed);
        Assert.NotEqual("1",await db.GetAsync<string>("License.Sakuga"));
        db.Fail=false; Assert.True(await e.ActivateAsync("SAKUGA-9QPJ-ZZTG-Z9EG"));
        var unavailable=new SakugaEntitlementService(db,()=>"","test-secret-jangan-dipakai-rilis"); Assert.False(await unavailable.RevalidateAsync());
        Assert.NotEmpty((await db.GetAsync<string>("License.Sakuga.Code"))!); Assert.Equal("1",await db.GetAsync<string>("License.Sakuga"));
        Assert.True(await e.RevalidateAsync());
    }
    private sealed class FailingDatabase:IDatabase
    {
        private readonly FakeDatabase _inner=new(); public bool Fail=true; public string DatabasePath=>":memory:";
        public Task<T?> GetAsync<T>(string key) where T:class=>_inner.GetAsync<T>(key);
        public Task SetAsync<T>(string key,T value) where T:class {if(Fail&&key=="License.Sakuga.Kind")throw new IOException("TEST persistence failure");return _inner.SetAsync(key,value);}
        public Task DeleteAsync(string key)=>_inner.DeleteAsync(key);
        public Task<IEnumerable<T>> QueryAsync<T>(Func<T,bool> predicate) where T:class=>_inner.QueryAsync(predicate);
    }
}
