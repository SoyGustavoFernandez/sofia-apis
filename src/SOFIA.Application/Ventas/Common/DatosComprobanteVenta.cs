using SOFIA.Domain.Enums;

namespace SOFIA.Application.Ventas.Common;

// What the cashier chose to issue, a missing type keeps the boleta every existing client expects
public record DatosComprobanteVenta(TipoComprobante? Tipo = null, ClienteFacturaDto? ClienteFactura = null)
{
    public TipoComprobante TipoEfectivo => Tipo ?? TipoComprobante.Boleta;
}
