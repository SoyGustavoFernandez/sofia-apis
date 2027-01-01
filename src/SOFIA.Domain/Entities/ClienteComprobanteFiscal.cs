namespace SOFIA.Domain.Entities;

// Buyer as printed on a fiscal document, the type is a SUNAT catalog 06 code
public sealed record ClienteComprobanteFiscal(string TipoDocumento, string Numero, string Nombre, string? Direccion = null);
