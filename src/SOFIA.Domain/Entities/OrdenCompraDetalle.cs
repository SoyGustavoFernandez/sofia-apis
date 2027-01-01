using SOFIA.Domain.Common;

namespace SOFIA.Domain.Entities;

// Quantities are in the ordered unit (box, blister or base unit); the name and factor are frozen when ordered
public sealed class OrdenCompraDetalle : BaseEntity
{
    private OrdenCompraDetalle() { }

    public Guid OrdenId { get; private set; }
    public Guid ProductoId { get; private set; }
    public string ProductoNombre { get; private set; } = string.Empty;
    public Guid? PresentacionId { get; private set; }
    public string UnidadDescripcion { get; private set; } = string.Empty;
    public decimal FactorUnidadBase { get; private set; }
    public decimal Cantidad { get; private set; }
    public decimal CantidadRecibida { get; private set; }
    public decimal CostoUnitarioBaseEsperado { get; private set; }

    internal static OrdenCompraDetalle Create(Guid ordenId, LineaOrdenCompra linea) => new()
    {
        OrdenId = ordenId,
        ProductoId = linea.ProductoId,
        ProductoNombre = linea.ProductoNombre,
        PresentacionId = linea.PresentacionId,
        UnidadDescripcion = linea.UnidadDescripcion,
        FactorUnidadBase = linea.FactorUnidadBase,
        Cantidad = linea.Cantidad,
        CostoUnitarioBaseEsperado = linea.CostoUnitarioBaseEsperado
    };

    internal void RegistrarRecepcion(decimal cantidad) => CantidadRecibida += cantidad;
}
