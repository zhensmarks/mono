using BMachine.SDK;
namespace BMachine.UI.Services;
/// <summary>Permanent offline machine-bound entitlement. Only signed proof is trusted.</summary>
public sealed class SakugaEntitlementService
{
    public const string LicenseKey = "License.Sakuga.SignedCode";
    private readonly IDatabase _db;
    private readonly Func<string> _identity;
    public bool IsLicensed { get; private set; }
    public string MachineId => _identity();
    public string Status { get; private set; } = StatusText("settingsmsg.sakuga.locked", "Sakuga locked — activation required for this PC");
    private static string StatusText(string key, string fallback) =>
        LocalizationRuntime.Current?.GetString(key, fallback) ?? fallback;

    public SakugaEntitlementService(IDatabase db, Func<string>? identity = null)
    { _db=db; _identity=identity ?? SakugaMachineIdentity.Read; }
    public async Task<bool> RevalidateAsync()
    {
        try { IsLicensed=SakugaSignedLicense.Validate(await _db.GetAsync<string>(LicenseKey) ?? "",MachineId,SakugaLicensePublicKey.Pem); }
        catch { IsLicensed=false; }
        Status=IsLicensed?StatusText("settingsmsg.sakuga.active", "Sakuga active — permanent license for this PC"):StatusText("settingsmsg.sakuga.locked", "Sakuga locked — activation required for this PC");
        return IsLicensed;
    }
    public async Task<bool> ActivateAsync(string code)
    {
        if(!SakugaSignedLicense.Validate(code,MachineId,SakugaLicensePublicKey.Pem))
        { Status=StatusText("settingsmsg.sakuga.invalidCode", "Invalid code or code not issued for this PC"); return false; }
        await _db.SetAsync(LicenseKey,code);
        return await RevalidateAsync();
    }
}
