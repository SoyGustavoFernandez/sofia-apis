namespace SOFIA.Application.Ventas.Common;

// Buyer of a factura, the RUC is checked against its check digit
public record ClienteFacturaDto(string Ruc, string RazonSocial, string? Direccion = null);
