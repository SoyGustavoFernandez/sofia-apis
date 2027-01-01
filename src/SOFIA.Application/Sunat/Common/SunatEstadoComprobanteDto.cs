using SOFIA.Domain.Enums;

namespace SOFIA.Application.Sunat.Common;

// Tax status of one comprobante, never carries the API key nor the billing API document id
public record SunatEstadoComprobanteDto(
    Guid ComprobanteId,
    TipoComprobante? TipoComprobante,
    string Serie,
    int Numero,
    string NumeroCompleto,
    string EstadoComprobante,
    EstadoEnvioSunat? EstadoEnvio,
    bool EsBaja,
    string? UltimoCodigo,
    string? SunatCodigo,
    string? SunatMensaje,
    IReadOnlyList<SunatAdvertenciaDto> Advertencias,
    string? DigestValue,
    int Intentos,
    DateTime? ProximoIntentoUtc,
    DateTime? EnviadoUtc,
    DateTime? AceptadoUtc,
    bool PuedeReintentar,
    bool DocumentoDisponible,
    bool PuedeReemitir,
    bool PuedeEmitirNotaAnulacion,
    bool Reemplazado,
    string ClienteTipoDocumento,
    string ClienteNumero,
    string ClienteNombre,
    string? ClienteDireccion,
    string FormatoImpresion,
    bool FacturacionHabilitada);
