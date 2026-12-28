using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BMachine.UI.Services;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class SakugaSignedLicenseTests
{
    private const string Machine = "AAAAAAAA-1111-2222-3333-444444444444";

    [Fact]
    public void SignedPermanentLicenseMatchesTrimmedCaseInsensitiveRawIdentity()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var token = Sign(key, Payload());
        Assert.True(SakugaSignedLicense.Validate(token, "  " + Machine.ToLowerInvariant() + "  ", key.ExportSubjectPublicKeyInfoPem()));
        Assert.False(SakugaSignedLicense.Validate(token, Machine.Replace("-", ""), key.ExportSubjectPublicKeyInfoPem()));
    }

    [Theory]
    [InlineData(1, "sakuga")]
    [InlineData(3, "sakuga")]
    [InlineData(2, "admin")]
    [InlineData(2, "Sakuga")]
    public void RejectsSignedWrongVersionOrFeature(int version, string feature)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        Assert.False(SakugaSignedLicense.Validate(Sign(key, Payload(version, feature)), Machine, key.ExportSubjectPublicKeyInfoPem()));
    }

    [Fact]
    public void RejectsDifferentMachineAndLowercaseHash()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var pem = key.ExportSubjectPublicKeyInfoPem();
        Assert.False(SakugaSignedLicense.Validate(Sign(key, Payload()), "OTHER-PC", pem));
        Assert.False(SakugaSignedLicense.Validate(Sign(key, Payload(machine: SakugaSignedLicense.MachineHash(Machine).ToLowerInvariant())), Machine, pem));
    }

    [Fact]
    public void RejectsTamperedPayloadSignatureAndDifferentIssuer()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var token = Sign(key, Payload());
        var parts = token.Split('.');
        var pem = key.ExportSubjectPublicKeyInfoPem();
        Assert.False(SakugaSignedLicense.Validate(token, Machine, other.ExportSubjectPublicKeyInfoPem()));
        Assert.False(SakugaSignedLicense.Validate("SAKUGA2." + Encode(Payload(issued: "2001-01-01T00:00:00Z")) + "." + parts[2], Machine, pem));
        var signature = Convert.FromBase64String(parts[2].Replace('-', '+').Replace('_', '/') + "==");
        signature[0] ^= 1;
        Assert.False(SakugaSignedLicense.Validate(parts[0] + "." + parts[1] + "." + Encode(signature), Machine, pem));
        var der = key.SignData(Payload(), HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        Assert.False(SakugaSignedLicense.Validate("SAKUGA2." + parts[1] + "." + Encode(der), Machine, pem));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("SAKUGA-ADMIN-XMYD-9RWA")]
    [InlineData("SAKUGA2..")]
    [InlineData("SAKUGA2.!.!")]
    [InlineData("SAKUGA2.e30.AA.extra")]
    public void MalformedTokensFailClosed(string? token)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        Assert.False(SakugaSignedLicense.Validate(token, Machine, key.ExportSubjectPublicKeyInfoPem()));
    }

    [Fact]
    public void RejectsOversizeWhitespacePaddingAndSignatureAliases()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var token = Sign(key, Payload());
        var pem = key.ExportSubjectPublicKeyInfoPem();
        Assert.False(SakugaSignedLicense.Validate(new string('x', 4097), Machine, pem));
        Assert.False(SakugaSignedLicense.Validate(" " + token, Machine, pem));
        Assert.False(SakugaSignedLicense.Validate(token + "=", Machine, pem));
        // A 64-byte signature has four unused bits in its final base64url character.
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";
        var alias = token[..^1] + alphabet[alphabet.IndexOf(token[^1]) + 1];
        Assert.False(SakugaSignedLicense.Validate(alias, Machine, pem));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("not-json")]
    [InlineData("{\"version\":2,\"feature\":\"sakuga\",\"machine\":\"HASH\",\"issued\":null}")]
    [InlineData("{\"version\":2,\"feature\":\"sakuga\",\"machine\":\"HASH\",\"issued\":\"\"}")]
    [InlineData("{\"version\":2,\"feature\":\"sakuga\",\"machine\":\"HASH\",\"issued\":\"old\",\"expiry\":\"never\"}")]
    [InlineData("{\"version\":2,\"version\":2,\"feature\":\"sakuga\",\"machine\":\"HASH\",\"issued\":\"old\"}")]
    [InlineData("{\"version\":\"2\",\"feature\":\"sakuga\",\"machine\":\"HASH\",\"issued\":\"old\"}")]
    public void RejectsSignedMalformedSchema(string json)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        json = json.Replace("HASH", SakugaSignedLicense.MachineHash(Machine));
        Assert.False(SakugaSignedLicense.Validate(Sign(key, Encoding.UTF8.GetBytes(json)), Machine, key.ExportSubjectPublicKeyInfoPem()));
    }

    [Fact]
    public void RejectsMissingIdentityInvalidKeyPrivateKeyAndWrongCurve()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var wrongCurve = ECDsa.Create(ECCurve.NamedCurves.nistP384);
        var token = Sign(key, Payload());
        var pem = key.ExportSubjectPublicKeyInfoPem();
        Assert.False(SakugaSignedLicense.Validate(token, null, pem));
        Assert.False(SakugaSignedLicense.Validate(token, "  ", pem));
        Assert.False(SakugaSignedLicense.Validate(token, Machine, null));
        Assert.False(SakugaSignedLicense.Validate(token, Machine, "broken PEM"));
        Assert.False(SakugaSignedLicense.Validate(token, Machine, "-----BEGIN PUBLIC KEY-----\nbroken\n-----END PUBLIC KEY-----"));
        Assert.False(SakugaSignedLicense.Validate(token, Machine, key.ExportPkcs8PrivateKeyPem()));
        Assert.False(SakugaSignedLicense.Validate(Sign(wrongCurve, Payload()), Machine, wrongCurve.ExportSubjectPublicKeyInfoPem()));
    }

    private static byte[] Payload(int version = 2, string feature = "sakuga", string? machine = null, string issued = "2000-01-01T00:00:00Z") =>
        JsonSerializer.SerializeToUtf8Bytes(new
        {
            version,
            feature,
            machine = machine ?? Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Machine.Trim().ToLowerInvariant()))),
            issued
        });

    private static string Encode(byte[] data) => Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    private static string Sign(ECDsa key, byte[] payload) => "SAKUGA2." + Encode(payload) + "." + Encode(key.SignData(payload, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
}
