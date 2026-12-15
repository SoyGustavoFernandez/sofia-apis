using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;

namespace SOFIA.Infrastructure.Sunat;

public sealed class SunatBillingOptions
{
    public const string SectionName = "SunatBilling";
    public const int EncryptionKeyBytes = 32;

    // Empty keeps the integration off
    public string BaseUrl { get; set; } = string.Empty;

    // Base64 of 32 random bytes, it protects the secrets of every company stored in the database
    public string EncryptionKey { get; set; } = string.Empty;

    // Retired keys that can still read secrets saved before a rotation; they never encrypt
    public string[] PreviousEncryptionKeys { get; set; } = [];

    // The API answers after calling SUNAT, so it is longer than usual
    [Range(1, 600)]
    public int TimeoutSeconds { get; set; } = 90;

    [Range(1, 3600)]
    public int PollSeconds { get; set; } = 10;

    public bool Habilitado => !string.IsNullOrWhiteSpace(BaseUrl);

    // The trailing slash keeps a path prefix of the base URL when the relative routes are appended
    public bool TryGetBaseUri(out Uri? uri) =>
        Uri.TryCreate($"{(BaseUrl ?? string.Empty).Trim().TrimEnd('/')}/", UriKind.Absolute, out uri)
        && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
        && uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0;

    public bool TryGetEncryptionKey(out byte[] key) => TryParseKey(EncryptionKey, out key);

    // A short fingerprint stored with each secret tells which key encrypted it, without revealing the key
    public static string KeyIdOf(byte[] key) => Convert.ToHexString(SHA256.HashData(key))[..8].ToLowerInvariant();

    // The current key first, then the retired ones that still decrypt
    public IEnumerable<byte[]> DecryptionKeys()
    {
        if (TryGetEncryptionKey(out var current))
        {
            yield return current;
        }

        foreach (var previous in PreviousEncryptionKeys ?? [])
        {
            if (TryParseKey(previous, out var key))
            {
                yield return key;
            }
        }
    }

    public bool AllPreviousKeysAreValid() => (PreviousEncryptionKeys ?? []).All(k => TryParseKey(k, out _));

    private static bool TryParseKey(string? encoded, out byte[] key)
    {
        // The extra room tells a longer key apart from a valid one
        var buffer = new byte[EncryptionKeyBytes + 1];
        var valid = Convert.TryFromBase64String(encoded ?? string.Empty, buffer, out var written) && written == EncryptionKeyBytes;
        key = valid ? buffer[..EncryptionKeyBytes] : [];
        return valid;
    }
}
