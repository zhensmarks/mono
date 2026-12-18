using BMachine.SDK;
namespace BMachine.UI.Services;

/// <summary>Flag-only state is never proof. Commit marker is written last and all fields read back.</summary>
public sealed class SakugaEntitlementService
{
    private readonly IDatabase _db;
    private readonly Func<string> _identity;
    private readonly string _secret;
    private readonly SemaphoreSlim _gate = new(1, 1);
    public bool IsLicensed { get; private set; }
    public string MachineId => _identity();
    public string Status { get; private set; } = "Belum diaktifkan";
    public SakugaEntitlementService(IDatabase db, Func<string>? identity = null, string? secret = null)
    { _db = db; _identity = identity ?? SakugaMachineIdentity.Read; _secret = secret ?? SakugaLegacyKey.Value; }
    public async Task<bool> RevalidateAsync()
    {
        await _gate.WaitAsync();
        try { return await ReadProofAsync(); }
        finally { _gate.Release(); }
    }
    private async Task<bool> ReadProofAsync()
    {
        IsLicensed = false;
        try
        {
            var code = await _db.GetAsync<string>("License.Sakuga.Code") ?? "";
            var kind = await _db.GetAsync<string>("License.Sakuga.Kind");
            var flag = await _db.GetAsync<string>("License.Sakuga");
            var result = SakugaLicenseValidator.Validate(code, MachineId, _secret);
            IsLicensed = flag == "1" && ((kind == "buyer" && result == SakugaLicenseResult.Buyer) || (kind == "admin" && result == SakugaLicenseResult.Admin));
            Status = IsLicensed ? "Sakuga aktif" : result == SakugaLicenseResult.NoMachineId ? "ID komputer tidak tersedia; aktivasi tersimpan dipertahankan" : "Sakuga terkunci — masukkan kode valid";
        }
        catch { Status = "Penyimpanan aktivasi tidak tersedia"; }
        return IsLicensed;
    }
    public async Task<bool> ActivateAsync(string code)
    {
        await _gate.WaitAsync();
        try
        {
            IsLicensed = false;
            var result = SakugaLicenseValidator.Validate(code, MachineId, _secret);
            if (result is not (SakugaLicenseResult.Buyer or SakugaLicenseResult.Admin))
            { Status = result switch { SakugaLicenseResult.WrongMachine => "Kode ini untuk komputer lain", SakugaLicenseResult.NoMachineId => "ID komputer tidak tersedia", SakugaLicenseResult.InvalidFormat => "Format: SAKUGA-XXXX-XXXX-XXXX", _ => "Kode lisensi tidak valid" }; return false; }
            try
            {
                await _db.SetAsync("License.Sakuga", "0");
                await _db.SetAsync("License.Sakuga.Code", SakugaLicenseValidator.NormalizeCode(code));
                await _db.SetAsync("License.Sakuga.Kind", result == SakugaLicenseResult.Admin ? "admin" : "buyer");
                await _db.SetAsync("License.Sakuga", "1");
                return await ReadProofAsync();
            }
            catch { Status = "Aktivasi tidak tersimpan — coba lagi"; return false; }
        }
        finally { _gate.Release(); }
    }
}
