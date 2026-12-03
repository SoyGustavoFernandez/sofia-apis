using SOFIA.Domain.Common;

namespace SOFIA.Domain.Entities;

public sealed class LineaSolicitudTransferencia : BaseEntity
{
    private LineaSolicitudTransferencia() { }

    public Guid TransferenciaId { get; private set; }
    public Guid ProductoId { get; private set; }
    // Null when the line is expressed in the base unit of the product
    public Guid? PresentacionId { get; private set; }
    public decimal UnidadesPorPresentacion { get; private set; }
    public decimal CantidadSolicitada { get; private set; }
    public decimal CantidadAceptada { get; private set; }
    public DateTimeOffset? ReservaHasta { get; private set; }

    public static Result<LineaSolicitudTransferencia> Crear(Guid transferenciaId, PresentacionVenta presentacion, decimal cantidad)
    {
        if (transferenciaId == Guid.Empty || !CantidadValida(cantidad) || cantidad == 0 || !EsEntera(cantidad) || !CantidadValida(presentacion.CantidadUnidadesBase)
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

    public static Result<LineaSolicitudTransferencia> CrearEnUnidadBase(Guid transferenciaId, Guid productoId, decimal cantidad)
    {
        if (transferenciaId == Guid.Empty || productoId == Guid.Empty || !CantidadValida(cantidad) || cantidad == 0)
        {
            return Result.Failure<LineaSolicitudTransferencia>(Error.Validation("Transferencia.Linea.Invalida", "Invalid transfer line or quantity."));
        }

        return Result.Success(new LineaSolicitudTransferencia
        {
            TransferenciaId = transferenciaId,
            ProductoId = productoId,
            UnidadesPorPresentacion = 1,
            CantidadSolicitada = cantidad
        });
    }

    public Result Reservar(decimal cantidad, decimal disponibleBase, DateTimeOffset ahora)
    {
        if (ReservaHasta.HasValue || CantidadAceptada != 0 || cantidad <= 0 || cantidad > CantidadSolicitada || !CantidadValida(cantidad) || !RespetaPresentacion(cantidad)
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
        if (ReservaHasta is null || ReservaHasta <= ahora || cantidad >= CantidadAceptada || !CantidadValida(cantidad) || !RespetaPresentacion(cantidad)
            || !CantidadValida(cantidad * UnidadesPorPresentacion))
        {
            return Result.Failure(Error.Validation("Transferencia.Reserva.ReduccionInvalida", "Cannot reduce this reservation."));
        }

        CantidadAceptada = cantidad;
        return Result.Success();
    }

    public void LiberarReserva() => ReservaHasta = null;

    // Presentations only move whole; base units may have decimals
    private bool RespetaPresentacion(decimal cantidad) => PresentacionId is null || EsEntera(cantidad);

    private static bool EsEntera(decimal cantidad) => decimal.Truncate(cantidad) == cantidad;

    private static bool CantidadValida(decimal cantidad) => cantidad is >= 0 and <= 99999999.9999m && decimal.Round(cantidad, 4) == cantidad;
}
