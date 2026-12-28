using System.Security.Cryptography;
using System.Text;

namespace BMachine.UI.Services;
public enum SakugaLicenseResult { Buyer, Admin, InvalidFormat, WrongCode, WrongMachine, NoMachineId }

/// <summary>Legacy offline HMAC verifier. No generator or diagnostic code output.</summary>
public static class SakugaLicenseValidator
{
    private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
    public static string NormalizeMachine(string? raw) => new((raw ?? "").Where(char.IsAsciiLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
    public static string NormalizeCode(string? raw) => new((raw ?? "").Where(c => c != '-' && !char.IsWhiteSpace(c)).Select(char.ToUpperInvariant).ToArray());
    private static string Bits(byte[] bytes, int count)
    {
        var result = new StringBuilder(count);
        for (int i = 0; i < count; i++)
        {
            int value = 0;
            for (int j = 0; j < 5; j++) { int bit = i * 5 + j; value = (value << 1) | ((bytes[bit / 8] >> (7 - bit % 8)) & 1); }
            result.Append(Alphabet[value]);
        }
        return result.ToString();
    }
    private static bool Equal(string a, string b) => CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(a), Encoding.ASCII.GetBytes(b));
    public static SakugaLicenseResult Validate(string code, string machine, string secret)
    {
        code = NormalizeCode(code);
        bool admin = code.StartsWith("SAKUGAADMIN", StringComparison.Ordinal);
        string prefix = admin ? "SAKUGAADMIN" : "SAKUGA";
        if (!code.StartsWith(prefix, StringComparison.Ordinal)) return SakugaLicenseResult.InvalidFormat;
        string rest = code[prefix.Length..];
        if (rest.Length != (admin ? 8 : 12) || rest.Any(c => !Alphabet.Contains(c))) return SakugaLicenseResult.InvalidFormat;
        machine = NormalizeMachine(machine);
        if (!admin && machine.Length == 0) return SakugaLicenseResult.NoMachineId;
        if (!admin && !Equal(rest[..4], Bits(SHA256.HashData(Encoding.UTF8.GetBytes(machine)), 4))) return SakugaLicenseResult.WrongMachine;
        var message = admin ? "sakuga-license-admin-v1" : "sakuga-license-v1:" + machine;
        var tag = Bits(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(message)), 8);
        return Equal(admin ? rest : rest[4..], tag) ? (admin ? SakugaLicenseResult.Admin : SakugaLicenseResult.Buyer) : SakugaLicenseResult.WrongCode;
    }
}
