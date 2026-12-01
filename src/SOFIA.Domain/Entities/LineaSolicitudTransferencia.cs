using SOFIA.Domain.Common;

namespace SOFIA.Domain.Entities;

public sealed class LineaSolicitudTransferencia : BaseEntity
{
    private LineaSolicitudTransferencia() { }

    public Guid TransferenciaId { get; private set; }
    public Guid ProductoId { get; private set; }
    public Guid PresentacionId { get; private set; }
    public decimal UnidadesPorPresentacion { get; private set; }
    public decimal CantidadSolicitada { get; private set; }
    public decimal CantidadAceptada { get; private set; }
    public DateTimeOffset? ReservaHasta { get; private set; }

    public static Result<LineaSolicitudTransferencia> Crear(Guid transferenciaId, PresentacionVenta presentacion, decimal cantidad)
    {
        if (transferenciaId == Guid.Empty || !CantidadValida(cantidad) || cantidad == 0 || !CantidadValida(presentacion.CantidadUnidadesBase)
            || !CantidadValida(cantidad * presentacion.CantidadUnidadesBase))
        {
            return Result.Failure<LineaSolicitudTransferencia>(Error.Validation("Transferencia.Linea.Invalida", "Invalid transfer line or quantity."));
        }

        return Result.Success(new LineaSolicitudTransferencia
        {
            TransferenciaId = transferenciaId,
            ProductoId = presentacion.ProductoId,
            PresentacionId = presentacion.Id,
            UnidadesPorPresentacion = presentacion.CantidadUnidadesBase,
            CantidadSolicitada = cantidad
        });
    }

    public Result Reservar(decimal cantidad, decimal disponibleBase, DateTimeOffset ahora)
    {
        if (ReservaHasta.HasValue || CantidadAceptada != 0 || cantidad <= 0 || cantidad > CantidadSolicitada || !CantidadValida(cantidad)
            || !CantidadValida(cantidad * UnidadesPorPresentacion) || cantidad * UnidadesPorPresentacion > disponibleBase)
        {
            return Result.Failure(Error.Validation("Transferencia.Reserva.Invalida", "Cannot reserve this quantity."));
        }

        CantidadAceptada = cantidad;
        ReservaHasta = ahora.AddHours(24);
        return Result.Success();
    }

    public Result ReducirReserva(decimal cantidad, DateTimeOffset ahora)
    {
        if (ReservaHasta is null || ReservaHasta <= ahora || cantidad >= CantidadAceptada || !CantidadValida(cantidad)
            || !CantidadValida(cantidad * UnidadesPorPresentacion))
        {
            return Result.Failure(Error.Validation("Transferencia.Reserva.ReduccionInvalida", "Cannot reduce this reservation."));
        }

        CantidadAceptada = cantidad;
        return Result.Success();
    }

    public void LiberarReserva() => ReservaHasta = null;

    private static bool CantidadValida(decimal cantidad) => cantidad is >= 0 and <= 99999999.9999m && decimal.Round(cantidad, 4) == cantidad;
}
