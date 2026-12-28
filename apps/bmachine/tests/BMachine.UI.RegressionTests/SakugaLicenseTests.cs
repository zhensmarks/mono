using BMachine.UI.Services;
using Xunit;
namespace BMachine.UI.RegressionTests;
public class SakugaLicenseTests
{
    [Fact]
    public void LegacyTestSecretVectorsValidateWithoutProductionKey()
    {
        var type = typeof(ThemeService).Assembly.GetType("BMachine.UI.Services.SakugaLicenseValidator");
        Assert.NotNull(type);
        var validate = type!.GetMethod("Validate")!;
        string Check(string code, string machine) => validate.Invoke(null, new object[] { code, machine, "test-secret-jangan-dipakai-rilis" })!.ToString()!;
        Assert.Equal("Buyer", Check("SAKUGA-9QPJ-ZZTG-Z9EG", "AAAAAAAA-1111-2222-3333-444444444444"));
        Assert.Equal("Admin", Check("SAKUGA-ADMIN-XMYD-9RWA", ""));
        Assert.Equal("Buyer", Check(" sakuga 9qpj zztg z9eg ", "aaaaaaaa111122223333444444444444"));
        Assert.Equal("WrongMachine", Check("SAKUGA-9QPJ-ZZTG-Z9EG", "OTHER"));
        Assert.Equal("NoMachineId", Check("SAKUGA-9QPJ-ZZTG-Z9EG", ""));
        Assert.Equal("WrongCode", Check("SAKUGA-9QPJ-ZZTG-Z9E0", "AAAAAAAA-1111-2222-3333-444444444444"));
        Assert.Equal("InvalidFormat", Check("SAKUGA-9QPJ-ZZTG-Z9EI", "OTHER"));
    }
}
