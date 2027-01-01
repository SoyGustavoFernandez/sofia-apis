namespace SOFIA.Application.Sunat;

// Catalog 09 reasons the billing API accepts with lines, 13 (installments) has no SOFIA flow
public static class SunatMotivosNotaCredito
{
    public const string AnulacionOperacion = "01";

    public static readonly IReadOnlySet<string> Validos = new HashSet<string>(StringComparer.Ordinal) { "01", "02", "03", "05", "06", "07", "08", "09", "10" };

    public static bool EsValido(string? motivo) => motivo is not null && Validos.Contains(motivo);
}
