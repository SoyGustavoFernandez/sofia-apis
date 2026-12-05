using SOFIA.Domain.Enums;

namespace SOFIA.Application.Sunat;

// Customer rules shared by the charge validation and the payload, so both agree on who is anonymous
public static class SunatClientes
{
    public const decimal LimiteBoletaAnonima = 700m;
    public const int NumeroDocumentoMaxLength = 15;

    private const string SinDocumento = "0";

    // Anonymous for the billing API: no type, a number made only of zeros and dashes, or one the API cannot take
    public static bool EsAnonimo(string? tipoDocumento, string? numeroDocumento) =>
        string.IsNullOrWhiteSpace(tipoDocumento)
        || tipoDocumento == TipoDocumentoIdentidad.Varios
        || string.IsNullOrWhiteSpace(numeroDocumento)
        || numeroDocumento.All(c => c is '0' or '-')
        || !EsNumeroAceptado(tipoDocumento, numeroDocumento);

    // Mirrors the billing API's boleta customer check: allowed types, RUC check digit, 8-digit DNI, plain characters otherwise
    private static bool EsNumeroAceptado(string tipoDocumento, string numeroDocumento) =>
        numeroDocumento.Length <= NumeroDocumentoMaxLength && tipoDocumento switch
        {
            TipoDocumentoIdentidad.Ruc => SunatRuc.EsValido(numeroDocumento),
            TipoDocumentoIdentidad.Dni => numeroDocumento.Length == 8 && numeroDocumento.All(char.IsAsciiDigit),
            TipoDocumentoIdentidad.CarneExtranjeria or TipoDocumentoIdentidad.Pasaporte or SinDocumento => numeroDocumento.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'),
            _ => false,
        };

    // SUNAT requires the buyer of a boleta above S/ 700
    public static bool RequiereIdentificacion(decimal total) => Math.Round(total, 2, MidpointRounding.AwayFromZero) > LimiteBoletaAnonima;
}
