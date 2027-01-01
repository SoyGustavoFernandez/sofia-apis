using SOFIA.Domain.Common;
using SOFIA.Domain.Enums;

namespace SOFIA.Domain.Entities;

public sealed record LineaDevolucionProveedor(Guid RecepcionDetalleId, Guid LoteId, string ProductoNombre, string NumeroLote, decimal CantidadBase, decimal CostoUnitarioBase);

// Goods sent back to the supplier of one order, in base units
public sealed class DevolucionProveedor : BaseEntity
{
    public const int NotasMaxLength = 500;

    private readonly List<DevolucionProveedorDetalle> _detalles = [];

    private DevolucionProveedor() { }

    public Guid OrdenId { get; private set; }
    public Guid ProveedorId { get; private set; }
    public Guid SucursalId { get; private set; }
    public Guid EmpleadoId { get; private set; }
    public MotivoDevolucionProveedor Motivo { get; private set; }
    public string? Notas { get; private set; }
    public DateTimeOffset Fecha { get; private set; }
    public decimal Monto { get; private set; }

    // Credit that did not fit in an open debt and is applied to the next one
    public decimal SaldoFavor { get; private set; }

    public IReadOnlyCollection<DevolucionProveedorDetalle> Detalles => _detalles.AsReadOnly();

    public static Result<DevolucionProveedor> Create(
        Guid ordenId, Guid proveedorId, Guid sucursalId, Guid empleadoId, MotivoDevolucionProveedor motivo, string? notas,
        DateTimeOffset fecha, IReadOnlyList<LineaDevolucionProveedor> lineas)
    {
        if (ordenId == Guid.Empty || empleadoId == Guid.Empty || lineas.Count == 0 || lineas.Any(l => l.CantidadBase <= 0) || notas?.Length > NotasMaxLength)
        {
            return Result.Failure<DevolucionProveedor>(Error.Validation("DevolucionProveedor.Invalida", "The return data is not valid."));
        }

        var devolucion = new DevolucionProveedor
        {
            OrdenId = ordenId,
            ProveedorId = proveedorId,
            SucursalId = sucursalId,
            EmpleadoId = empleadoId,
            Motivo = motivo,
            Notas = string.IsNullOrWhiteSpace(notas) ? null : notas.Trim(),
            Fecha = fecha,
            Monto = Math.Round(lineas.Sum(l => l.CantidadBase * l.CostoUnitarioBase), 2, MidpointRounding.AwayFromZero)
        };
        devolucion.SaldoFavor = devolucion.Monto;
        devolucion._detalles.AddRange(lineas.Select(l => DevolucionProveedorDetalle.Create(devolucion.Id, l)));
        return Result.Success(devolucion);
    }

    public void ConsumirSaldo(decimal monto) => SaldoFavor -= Math.Clamp(monto, 0m, SaldoFavor);
}

public sealed class DevolucionProveedorDetalle : BaseEntity
{
    private DevolucionProveedorDetalle() { }

    public Guid DevolucionProveedorId { get; private set; }
    public Guid RecepcionDetalleId { get; private set; }
    public Guid LoteId { get; private set; }
    public string ProductoNombre { get; private set; } = string.Empty;
    public string NumeroLote { get; private set; } = string.Empty;
    public decimal CantidadBase { get; private set; }
    public decimal CostoUnitarioBase { get; private set; }

    internal static DevolucionProveedorDetalle Create(Guid devolucionId, LineaDevolucionProveedor linea) => new()
    {
        DevolucionProveedorId = devolucionId,
        RecepcionDetalleId = linea.RecepcionDetalleId,
        LoteId = linea.LoteId,
        ProductoNombre = linea.ProductoNombre,
        NumeroLote = linea.NumeroLote,
        CantidadBase = linea.CantidadBase,
        CostoUnitarioBase = linea.CostoUnitarioBase
    };
}
