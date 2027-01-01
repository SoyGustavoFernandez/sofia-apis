using SOFIA.Domain.Common;

namespace SOFIA.Domain.Entities;

public sealed class RecepcionCompraDetalle : BaseEntity
{
    private RecepcionCompraDetalle() { }

    public Guid RecepcionId { get; private set; }
    public Guid OrdenDetalleId { get; private set; }
    public Guid LoteId { get; private set; }
    public decimal Cantidad { get; private set; }
    public decimal CantidadBase { get; private set; }
    public decimal CostoUnitarioBase { get; private set; }

    public LoteInventario? Lote { get; }

    internal static RecepcionCompraDetalle Create(Guid recepcionId, OrdenCompraDetalle detalle, LineaRecepcion linea) => new()
    {
        RecepcionId = recepcionId,
        OrdenDetalleId = detalle.Id,
        LoteId = linea.LoteId,
        Cantidad = linea.Cantidad,
        CantidadBase = linea.Cantidad * detalle.FactorUnidadBase,
        CostoUnitarioBase = linea.CostoUnitarioBase
    };
}
