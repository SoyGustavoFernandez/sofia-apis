using SOFIA.Domain.Common;
using SOFIA.Domain.Enums;

namespace SOFIA.Domain.Entities;

// What one reception left owed to the supplier
public sealed class CuentaPorPagar : BaseEntity
{
    public const decimal MontoMaximo = 9_999_999_999m;

    private readonly List<PagoProveedor> _pagos = [];

    private CuentaPorPagar() { }

    public Guid ProveedorId { get; private set; }
    public Guid SucursalId { get; private set; }
    public Guid OrdenId { get; private set; }
    public Guid RecepcionId { get; private set; }
    public string? Documento { get; private set; }
    public decimal Monto { get; private set; }
    public decimal MontoPagado { get; private set; }

    // Returned goods lower the debt without being money paid
    public decimal MontoAcreditado { get; private set; }
    public DateOnly FechaEmision { get; private set; }
    public DateOnly FechaVencimiento { get; private set; }

    // Concurrency token: two payments from the same read cannot both fit in one balance
    public byte[] RowVersion { get; private set; } = [];

    public IReadOnlyCollection<PagoProveedor> Pagos => _pagos.AsReadOnly();

    public decimal Saldo => Monto - MontoPagado - MontoAcreditado;

    public static Result<CuentaPorPagar> Create(
        Guid proveedorId, Guid sucursalId, Guid ordenId, Guid recepcionId, string? documento, decimal monto, DateOnly emision, int diasCredito)
    {
        if (proveedorId == Guid.Empty || sucursalId == Guid.Empty || ordenId == Guid.Empty || recepcionId == Guid.Empty || monto is <= 0 or > MontoMaximo || diasCredito < 0)
        {
            return Result.Failure<CuentaPorPagar>(Error.Validation("CuentaPorPagar.Invalida", "The payable data is not valid."));
        }

        return Result.Success(new CuentaPorPagar
        {
            ProveedorId = proveedorId,
            SucursalId = sucursalId,
            OrdenId = ordenId,
            RecepcionId = recepcionId,
            Documento = documento,
            Monto = monto,
            FechaEmision = emision,
            FechaVencimiento = emision.AddDays(diasCredito)
        });
    }

    public Result<PagoProveedor> Pagar(decimal monto, DateOnly fecha, MetodoPago metodo, string? referencia, Guid empleadoId, Guid? sesionId = null)
    {
        if (monto <= 0 || decimal.Round(monto, 2) != monto || monto > Saldo)
        {
            return Result.Failure<PagoProveedor>(Error.Validation("CuentaPorPagar.Pago.Monto", "The payment must be positive and not exceed the balance."));
        }

        var pago = PagoProveedor.Create(Id, monto, fecha, metodo, referencia, empleadoId, sesionId);
        _pagos.Add(pago);
        MontoPagado += monto;
        return Result.Success(pago);
    }

    public Result AnularPago(Guid pagoId, Guid empleadoId, DateTimeOffset ahora)
    {
        var pago = _pagos.Find(p => p.Id == pagoId);
        if (pago is null || pago.AnuladoEn is not null)
        {
            return Result.Failure(Error.Conflict("CuentaPorPagar.Pago.NoAnulable", "That payment cannot be voided."), 409);
        }

        pago.Anular(empleadoId, ahora);
        MontoPagado -= pago.Monto;
        return Result.Success();
    }

    // Returns how much of the credit fitted in this payable
    public decimal Acreditar(decimal monto)
    {
        var aplicado = Math.Clamp(monto, 0m, Math.Max(Saldo, 0m));
        MontoAcreditado += aplicado;
        return aplicado;
    }
}
