namespace SOFIA.Application.Sunat.Common;

// Every comprobante of a sale (boleta or factura and its credit notes), oldest first
public record SunatEstadoVentaDto(Guid VentaId, bool FacturacionHabilitada, string FormatoImpresion, IReadOnlyList<SunatEstadoComprobanteDto> Comprobantes);
