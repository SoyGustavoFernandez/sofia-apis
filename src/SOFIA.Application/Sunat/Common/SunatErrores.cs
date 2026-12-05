using SOFIA.Domain.Common;

namespace SOFIA.Application.Sunat.Common;

public static class SunatErrores
{
    public static readonly Error ComprobanteNoEncontrado = Error.NotFound("SunatComprobante.NotFound", "The comprobante does not exist.");
    public static readonly Error ComprobanteOtraSucursal = Error.Forbidden("SunatComprobante.Forbidden", "Only comprobantes of your own branch can be read.");
    public static readonly Error VentaNoEncontrada = Error.NotFound("Venta.NotFound", "The sale does not exist.");
    public static readonly Error VentaOtraSucursal = Error.Forbidden("Venta.Forbidden", "Only sales of your own branch can be read.");
    public static readonly Error EnvioNoEncontrado = Error.NotFound("SunatEnvio.NotFound", "The comprobante has no delivery to the billing API.");
    public static readonly Error DocumentoNoDisponible = Error.Conflict("SunatArchivo.NoDisponible", "The billing API has not registered this comprobante yet.");
    public static readonly Error FormatoInvalido = Error.Validation("SunatArchivo.Formato.Invalido", "The format must be a4, ticket80 or ticket58.");
    public static readonly Error FacturacionNoConfigurada = Error.Conflict("SunatFacturacion.NoConfigurada", "Electronic billing is not enabled for this company.");
    public static readonly Error FacturacionNoDisponible = Error.Failure("SunatFacturacion.NoDisponible", "The billing API is not available.");
}
