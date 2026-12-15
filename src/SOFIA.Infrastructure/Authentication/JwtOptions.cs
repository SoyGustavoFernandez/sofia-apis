using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace SOFIA.Infrastructure.Authentication;

public class JwtOptions
{
    // HS256 needs a key of at least 256 bits
    public const int MinSecretKeyBytes = 32;

    public string SecretKey { get; init; } = string.Empty;

    // Retired keys that still validate tokens signed before a rotation; they never sign
    public string[] PreviousSecretKeys { get; init; } = [];

    public string Issuer { get; init; } = string.Empty;
    public string Audience { get; init; } = string.Empty;
    public int ExpiryMinutes { get; init; }

    // A short fingerprint of the key goes in the token header so the right key is picked without trying them all
    public static string KeyIdOf(string secret) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret)))[..16];

    public SymmetricSecurityKey SigningKey() => new(Encoding.UTF8.GetBytes(SecretKey)) { KeyId = KeyIdOf(SecretKey) };

    public IEnumerable<SecurityKey> ValidationKeys() =>
        new[] { SigningKey() }.Concat(PreviousSecretKeys.Where(k => !string.IsNullOrEmpty(k) && k != SecretKey)
            .Select(k => (SecurityKey)new SymmetricSecurityKey(Encoding.UTF8.GetBytes(k)) { KeyId = KeyIdOf(k) }));

    public void EnsureValid()
    {
        if (string.IsNullOrEmpty(SecretKey))
        {
            throw new InvalidOperationException("CRITICAL: JWT SecretKey is not configured. Provide Jwt:SecretKey via environment secrets.");
        }

        if (Encoding.UTF8.GetByteCount(SecretKey) < MinSecretKeyBytes)
        {
            throw new InvalidOperationException($"CRITICAL: JWT SecretKey must be at least {MinSecretKeyBytes} bytes long.");
        }

        if (PreviousSecretKeys.Any(k => !string.IsNullOrEmpty(k) && Encoding.UTF8.GetByteCount(k) < MinSecretKeyBytes))
        {
            throw new InvalidOperationException($"CRITICAL: every JWT previous key must be at least {MinSecretKeyBytes} bytes long.");
        }

        if (string.IsNullOrWhiteSpace(Issuer) || string.IsNullOrWhiteSpace(Audience))
        {
            throw new InvalidOperationException("CRITICAL: JWT Issuer and Audience must be configured.");
        }
    }
}
