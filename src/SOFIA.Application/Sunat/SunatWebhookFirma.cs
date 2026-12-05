using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace SOFIA.Application.Sunat;

// Header: t=<unix seconds>,v1=<hex HMAC-SHA256(secret, t + "." + body)>, checked over the raw bytes before parsing
public static class SunatWebhookFirma
{
    public const string Header = "X-Webhook-Signature";
    public const int ToleranciaSegundos = 300;

    public static bool EsValida(string? header, string secreto, byte[] cuerpo, DateTimeOffset ahora)
    {
        var partes = header?.Split(',') ?? [];
        if (string.IsNullOrEmpty(secreto) || partes.Length != 2
            || !partes[0].StartsWith("t=", StringComparison.Ordinal) || !partes[1].StartsWith("v1=", StringComparison.Ordinal)
            || !long.TryParse(partes[0].AsSpan(2), NumberStyles.None, CultureInfo.InvariantCulture, out var timestamp)
            || Math.Abs(ahora.ToUnixTimeSeconds() - timestamp) > ToleranciaSegundos)
        {
            return false;
        }

        // The whole secret string, "whsec_" included, is the HMAC key
        byte[] datos = [.. Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{timestamp}.")), .. cuerpo];
        var esperado = Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secreto), datos));
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(esperado), Encoding.ASCII.GetBytes(partes[1][3..]));
    }
}
