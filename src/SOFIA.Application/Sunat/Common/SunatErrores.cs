using SOFIA.Domain.Common;

namespace SOFIA.Application.Sunat.Common;

public static class SunatErrores
{
    public static readonly Error ComprobanteNoEncontrado = Error.NotFound("SunatComprobante.NotFound", "The comprobante does not exist.");
    public static readonly Error ComprobanteOtraSucursal = Error.Forbidden("SunatComprobante.Forbidden", "Only comprobantes of your own branch can be read.");
    public static readonly Error VentaNoEncontrada = Error.NotFound("Venta.NotFound", "The sale does not exist.");
    public static readonly Error VentaOtraSucursal = Error.Forbidden("Venta.Forbidden", "Only sales of your own branch can be read.");
    public static readonly Error EnvioNoEncontrado = Error.NotFound("SunatEnvio.NotFound", "The comprobante has no delivery to the billing API.");
    public static readonly Error ReemisionNoPermitida = Error.Conflict("SunatComprobante.Reemision.NoPermitida", "Only a document rejected by SUNAT, of a sale in force, can be issued again.");
    public static readonly Error YaReemitido = Error.Conflict("SunatComprobante.Reemision.YaReemitido", "The rejected document was already issued again.");
    public static readonly Error ClienteNoPermitido = Error.Validation("SunatComprobante.Cliente.NoPermitido", "A credit note keeps the customer of the document it credits.");
    public static readonly Error ClienteInvalido = Error.Validation("SunatComprobante.Cliente.Invalido", "The customer document is not valid for this type of comprobante.");
    public static readonly Error BoletaClienteRequerido = Error.Validation("Venta.Boleta.ClienteRequerido", "A boleta above S/ 700 needs an identified customer.");
    public static readonly Error SerieNoActiva = Error.Validation("SunatComprobante.Serie.NoActiva", "The branch has no active series for this document.");
    public static readonly Error DocumentoNoDisponible = Error.Conflict("SunatArchivo.NoDisponible", "The billing API has not registered this comprobante yet.");
    public static readonly Error FormatoInvalido = Error.Validation("SunatArchivo.Formato.Invalido", "The format must be a4, ticket80 or ticket58.");
    public static readonly Error FacturacionNoConfigurada = Error.Conflict("SunatFacturacion.NoConfigurada", "Electronic billing is not enabled for this company.");
    public static readonly Error FacturacionNoDisponible = Error.Failure("SunatFacturacion.NoDisponible", "The billing API is not available.");
}
