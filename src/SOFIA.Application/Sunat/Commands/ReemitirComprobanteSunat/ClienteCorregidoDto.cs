namespace SOFIA.Application.Sunat.Commands.ReemitirComprobanteSunat;

// Buyer to print on the new document, TipoDocumento is a SUNAT catalog 06 code ("-" for an anonymous boleta)
public record ClienteCorregidoDto(string TipoDocumento, string? Numero, string? Nombre, string? Direccion = null);
