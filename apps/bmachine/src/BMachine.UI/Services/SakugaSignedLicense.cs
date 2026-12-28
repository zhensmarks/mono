using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace BMachine.UI.Services;

/// <summary>
/// Permanent, machine-bound offline licenses. Only the issuer holds a private key.
/// Wire format: SAKUGA2.base64url(UTF8 JSON).base64url(64-byte P1363 signature).
/// Payload fields: version (2), feature ("sakuga"), machine (uppercase SHA256 hex), issued (string).
/// Issuers serialize those fields in that order, without whitespace. Verification signs the exact
/// received bytes; issued is informational, never an expiration date or an entitlement bypass.
/// </summary>
public static class SakugaSignedLicense
{
    public const int MaximumTokenLength = 4096;

    /// <summary>Preserves punctuation in the raw OS identity; only trims and folds case.</summary>
    public static string MachineHash(string machine) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(machine.Trim().ToLowerInvariant())));

    /// <summary>Fails closed on malformed input or invalid public-key configuration.</summary>
    public static bool Validate(string? token, string? machine, string? publicKeyPem)
    {
        if (string.IsNullOrEmpty(token) || token.Length > MaximumTokenLength ||
            string.IsNullOrWhiteSpace(machine) || string.IsNullOrWhiteSpace(publicKeyPem)) return false;
        try
        {
            var parts = token.Split('.');
            if (parts.Length != 3 || parts[0] != "SAKUGA2") return false;
            var payload = Decode(parts[1]);
            var signature = Decode(parts[2]);
            if (signature.Length != 64) return false;

            using var verifier = ECDsa.Create();
            // Accept public material only, never a private-key PEM accidentally shipped by an issuer.
            if (!publicKeyPem.TrimStart().StartsWith("-----BEGIN PUBLIC KEY-----", StringComparison.Ordinal)) return false;
            verifier.ImportFromPem(publicKeyPem);
            var parameters = verifier.ExportParameters(false);
            if (parameters.Curve.Oid.Value != ECCurve.NamedCurves.nistP256.Oid.Value) return false;
            if (!verifier.VerifyData(payload, signature, HashAlgorithmName.SHA256,
                    DSASignatureFormat.IeeeP1363FixedFieldConcatenation)) return false;

            using var document = JsonDocument.Parse(payload, new JsonDocumentOptions { MaxDepth = 4 });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return false;
            var fields = new HashSet<string>(StringComparer.Ordinal);
            foreach (var field in root.EnumerateObject())
            {
                if (!fields.Add(field.Name) || field.Name is not ("version" or "feature" or "machine" or "issued")) return false;
            }
            if (fields.Count != 4) return false;
            var version = root.GetProperty("version");
            var feature = root.GetProperty("feature");
            var boundMachine = root.GetProperty("machine");
            var issued = root.GetProperty("issued");
            return version.ValueKind == JsonValueKind.Number && version.TryGetInt32(out var v) && v == 2 &&
                feature.ValueKind == JsonValueKind.String && feature.GetString() == "sakuga" &&
                boundMachine.ValueKind == JsonValueKind.String && boundMachine.GetString() == MachineHash(machine) &&
                issued.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(issued.GetString());
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException or
                                        CryptographicException or JsonException or InvalidOperationException)
        {
            return false;
        }
    }

    private static byte[] Decode(string text)
    {
        if (text.Length == 0 || text.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '-' or '_')))
            throw new FormatException("Invalid base64url.");
        var padded = text.Replace('-', '+').Replace('_', '/');
        padded += new string('=', (4 - padded.Length % 4) % 4);
        var bytes = Convert.FromBase64String(padded);
        // Reject padding aliases and nonzero unused bits, not just decoder-accepted strings.
        if (Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_') != text)
            throw new FormatException("Noncanonical base64url.");
        return bytes;
    }
}
