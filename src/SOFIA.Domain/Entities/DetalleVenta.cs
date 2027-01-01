using SOFIA.Domain.Common;
using SOFIA.Domain.Enums;

namespace SOFIA.Domain.Entities;

public sealed class DetalleVenta : BaseEntity
{
    private DetalleVenta() { }

    public Guid VentaId { get; private set; }
    public Guid LoteId { get; private set; }
    public Guid? RecetaId { get; private set; }
    public decimal CantidadVendida { get; private set; }
    public decimal PrecioFijadoUnidad { get; private set; }
    public decimal CostoUnitarioHistorico { get; private set; }
    public Guid? PresentacionVentaId { get; private set; }
    public decimal? CantidadEnPresentacion { get; private set; }

    // Filled only when the line was discounted: the catalog unit price before it, and why
    public decimal? PrecioLista { get; private set; }
    public string? DescuentoMotivo { get; private set; }
    public const int DescuentoMotivoMaxLength = 100;

    public void RegistrarDescuento(decimal precioLista, string motivo)
    {
        PrecioLista = precioLista;
        DescuentoMotivo = motivo.Trim();
    }

    // Snapshot of the product at sale time
    public AfectacionIgv AfectacionIgv { get; private set; }

    // Navigation Properties
    public Venta? Venta { get; }
    public LoteInventario? Lote { get; }
    public PresentacionVenta? PresentacionVenta { get; }

    public static Result<DetalleVenta> Create(
        Guid loteId,
        decimal cantidad,
        decimal precioUnitario,
        decimal costoHistorico,
        Guid? recetaId = null,
        Guid? presentacionVentaId = null,
        decimal? cantidadEnPresentacion = null,
        AfectacionIgv afectacionIgv = AfectacionIgv.Gravado)
    {
        if (loteId == Guid.Empty)
        {
            return Result.Failure<DetalleVenta>(Error.Validation("DetalleVenta.LoteId", "Lote ID is required."));
        }

        if (cantidad <= 0)
        {
            return Result.Failure<DetalleVenta>(Error.Validation("DetalleVenta.Cantidad", "Quantity must be greater than zero."));
        }

        if (precioUnitario < 0)
        {
            return Result.Failure<DetalleVenta>(Error.Validation("DetalleVenta.PrecioUnitario", "Price cannot be negative."));
        }

        return Result.Success(new DetalleVenta
        {
            LoteId = loteId,
            CantidadVendida = cantidad,
            PrecioFijadoUnidad = precioUnitario,
            CostoUnitarioHistorico = costoHistorico,
            RecetaId = recetaId,
            PresentacionVentaId = presentacionVentaId,
            CantidadEnPresentacion = cantidadEnPresentacion,
            AfectacionIgv = afectacionIgv
        });
    }

    internal void SetVentaId(Guid ventaId) => VentaId = ventaId;
}
