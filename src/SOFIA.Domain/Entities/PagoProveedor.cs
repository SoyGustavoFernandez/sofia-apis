using SOFIA.Domain.Common;
using SOFIA.Domain.Enums;

namespace SOFIA.Domain.Entities;

// A payment is never deleted: voiding it keeps who and when
public sealed class PagoProveedor : BaseEntity
{
    public const int ReferenciaMaxLength = 100;

    private PagoProveedor() { }

    public Guid CuentaPorPagarId { get; private set; }
    public decimal Monto { get; private set; }
    public DateOnly Fecha { get; private set; }
    public MetodoPago Metodo { get; private set; }
    public string? Referencia { get; private set; }
    public Guid EmpleadoId { get; private set; }

    // The drawer the cash came out of; null when it was paid from somewhere else
    public Guid? SesionId { get; private set; }
    public DateTimeOffset? AnuladoEn { get; private set; }
    public Guid? AnuladoPorId { get; private set; }

    internal static PagoProveedor Create(Guid cuentaId, decimal monto, DateOnly fecha, MetodoPago metodo, string? referencia, Guid empleadoId, Guid? sesionId) => new()
    {
        CuentaPorPagarId = cuentaId,
        Monto = monto,
        Fecha = fecha,
        Metodo = metodo,
        Referencia = string.IsNullOrWhiteSpace(referencia) ? null : referencia.Trim(),
        EmpleadoId = empleadoId,
        SesionId = sesionId
    };

    internal void Anular(Guid empleadoId, DateTimeOffset ahora)
    {
        AnuladoEn = ahora;
        AnuladoPorId = empleadoId;
    }
}
