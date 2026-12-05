using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Sunat;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;

namespace SOFIA.Infrastructure.Sunat;

// AES-256-GCM stored as "v1." + base64(nonce, ciphertext, tag)
public sealed class SecretosSunat(IOptions<SunatBillingOptions> options) : ISecretosSunat
{
    private const string Prefijo = "v1.";
    private const int NonceBytes = 12;
    private const int TagBytes = 16;

    public Result<string> Cifrar(string valor, Guid empresaId, PropositoSecretoSunat proposito)
    {
        if (!options.Value.TryGetEncryptionKey(out var key))
        {
            return SinClave();
        }

        if (string.IsNullOrWhiteSpace(valor) || empresaId == Guid.Empty)
        {
            return Result.Failure<string>(Error.Validation("Sunat.Secreto.Requerido", "The secret and its company are required."));
        }

        var plano = Encoding.UTF8.GetBytes(valor);
        var datos = new byte[NonceBytes + plano.Length + TagBytes];
        RandomNumberGenerator.Fill(datos.AsSpan(0, NonceBytes));

        using (var aes = new AesGcm(key, TagBytes))
        {
            aes.Encrypt(
                datos.AsSpan(0, NonceBytes),
                plano,
                datos.AsSpan(NonceBytes, plano.Length),
                datos.AsSpan(NonceBytes + plano.Length),
                DatosAsociados(empresaId, proposito));
        }

        var cifrado = Prefijo + Convert.ToBase64String(datos);
        return cifrado.Length <= SunatTenantConfig.SecretoMaxLength
            ? Result.Success(cifrado)
            : Result.Failure<string>(Error.Validation("Sunat.Secreto.DemasiadoLargo", "The secret is too long."));
    }

    public Result<string> Descifrar(string cifrado, Guid empresaId, PropositoSecretoSunat proposito)
    {
        if (!options.Value.TryGetEncryptionKey(out var key))
        {
            return SinClave();
        }

        if (cifrado is null || !cifrado.StartsWith(Prefijo, StringComparison.Ordinal))
        {
            return Invalido();
        }

        try
        {
            var datos = Convert.FromBase64String(cifrado[Prefijo.Length..]);
            if (datos.Length <= NonceBytes + TagBytes)
            {
                return Invalido();
            }

            var plano = new byte[datos.Length - NonceBytes - TagBytes];
            using var aes = new AesGcm(key, TagBytes);
            aes.Decrypt(
                datos.AsSpan(0, NonceBytes),
                datos.AsSpan(NonceBytes, plano.Length),
                datos.AsSpan(NonceBytes + plano.Length),
                plano,
                DatosAsociados(empresaId, proposito));
            return Result.Success(Encoding.UTF8.GetString(plano));
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException)
        {
            // Wrong key, company, purpose or altered data all look the same
            return Invalido();
        }
    }

    private static byte[] DatosAsociados(Guid empresaId, PropositoSecretoSunat proposito) =>
        Encoding.UTF8.GetBytes($"sofia.sunat.v1|{empresaId:D}|{proposito}");

    private static Result<string> SinClave() =>
        Result.Failure<string>(Error.Failure("Sunat.Cifrado.NoConfigurado", "The encryption key of the billing integration is not configured."), 503);

    private static Result<string> Invalido() =>
        Result.Failure<string>(Error.Failure("Sunat.Secreto.Invalido", "The stored secret cannot be read."), 500);
}
