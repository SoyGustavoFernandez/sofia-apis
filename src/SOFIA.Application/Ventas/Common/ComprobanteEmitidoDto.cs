namespace SOFIA.Application.Ventas.Common;

// Issued locally as NoEnviado; the SUNAT delivery state is read from the billing status endpoints
public record ComprobanteEmitidoDto(
    string Tipo,
    string Numero,
    string EstadoAceptacion,
    string? UrlVerificacion,
    string? UrlXml,
    string? UrlCdr,
    string? EmisorRazonSocial,
    string? EmisorRuc,
    string? SucursalDireccion,
    string ClienteTipoDocumento,
    string ClienteNumeroDocumento,
    string ClienteNombre,
    string? ClienteDireccion = null);
