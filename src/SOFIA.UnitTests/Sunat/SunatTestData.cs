using System.Reflection;
using System.Security.Cryptography;
using SOFIA.Domain.Common;

namespace SOFIA.UnitTests.Sunat;

// Shared builders for the billing tests, every key-like value is random so nothing secret is committed
internal static class SunatTestData
{
    private static readonly int[] Pesos = [5, 4, 3, 2, 7, 6, 5, 4, 3, 2];

    // A RUC with a correct check digit, built from a random company prefix
    public static string RucValido(string prefijo = "20")
    {
        var cuerpo = prefijo + string.Concat(Enumerable.Range(0, 10 - prefijo.Length).Select(_ => RandomNumberGenerator.GetInt32(10)));
        var suma = cuerpo.Select((c, i) => (c - '0') * Pesos[i]).Sum();
        var digito = (11 - (suma % 11)) switch
        {
            10 => 0,
            11 => 1,
            var d => d
        };
        return cuerpo + digito;
    }

    public static string RucConDigitoErrado()
    {
        var ruc = RucValido();
        return ruc[..10] + (char)('0' + ((ruc[10] - '0' + 1) % 10));
    }

    public static string Secreto() => "whsec_" + Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

    public static string ApiKey() => Convert.ToHexString(RandomNumberGenerator.GetBytes(24));

    public static T ConTenant<T>(this T entidad, Guid empresaId)
        where T : BaseEntity
    {
        typeof(BaseEntity).GetProperty(nameof(BaseEntity.TenantId))!.SetValue(entidad, empresaId);
        return entidad;
    }

    public static void Asignar<T>(this T entidad, string propiedad, object? valor)
    {
        var tipo = typeof(T);
        var campo = tipo.GetField($"<{propiedad}>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic);
        if (campo is not null)
        {
            campo.SetValue(entidad, valor);
            return;
        }

        tipo.GetProperty(propiedad, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!.SetValue(entidad, valor);
    }
}
