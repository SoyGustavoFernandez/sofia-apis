using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Extensions;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Transferencias.Queries.GetDisponibilidadTransferencia;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;

namespace SOFIA.Application.Transferencias.Commands.ModificarTransferencia;

public sealed class ModificarTransferenciaCommandHandler(IApplicationDbContext context, ICurrentUser currentUser, IRequestHandler<GetDisponibilidadTransferenciaQuery, Result<DisponibilidadTransferenciaDto>> disponibilidad)
    : IRequestHandler<ModificarTransferenciaCommand, Result>
{
    public async Task<Result> Handle(ModificarTransferenciaCommand request, CancellationToken cancellationToken)
    {
        var sede = currentUser.GetSucursalId();
        if (sede.IsFailure)
        {
            return Result.Failure(sede.Error);
        }

        var cab = await context.Transferencias.SingleOrDefaultAsync(item => item.Id == request.Id && (item.SucursalOrigenId == sede.Value || item.SucursalDestinoId == sede.Value), cancellationToken);
        if (cab is null)
        {
            return Result.Failure(Error.NotFound("Transferencia.NotFound", "Transfer not found."), 404);
        }

        var ahora = DateTimeOffset.UtcNow;
        if (cab.TransferenciaOriginalId.HasValue || cab.EstadoAl(ahora) is not (EstadoLogistico.Iniciada or EstadoLogistico.Aprobada))
        {
            return Result.Failure(Error.Validation("Transferencia.EstadoLogistico", "Cannot modify this transfer."));
        }

        var anteriores = await context.LineasSolicitudTransferencia.Where(linea => linea.TransferenciaId == cab.Id).ToListAsync(cancellationToken);
        var cantidades = request.Lineas.ToDictionary(linea => linea.PresentacionId, linea => linea.Cantidad);
        if (cab.EstadoLogistico == EstadoLogistico.Aprobada && sede.Value == cab.SucursalOrigenId && cantidades.Keys.All(id => anteriores.Exists(linea => linea.PresentacionId == id && cantidades[id] <= linea.CantidadAceptada)))
        {
            foreach (var linea in anteriores)
            {
                var nueva = cantidades.GetValueOrDefault(linea.PresentacionId);
                if (nueva == linea.CantidadAceptada)
                {
                    continue;
                }

                var reduccion = linea.ReducirReserva(nueva, ahora);
                if (reduccion.IsFailure)
                {
                    return reduccion;
                }
            }
        }
        else
        {
            var repropuesta = cab.Reproponer(sede.Value, ahora);
            if (repropuesta.IsFailure)
            {
                return repropuesta;
            }

            var usado = new Dictionary<Guid, decimal>();
            foreach (var item in request.Lineas.Where(linea => linea.Cantidad > 0))
            {
                var pres = await context.PresentacionesVenta.SingleOrDefaultAsync(p => p.Id == item.PresentacionId, cancellationToken);
                if (pres is null)
                {
                    return Result.Failure(Error.NotFound("Transferencia.PresentacionNotFound", "Presentation not found."), 404);
                }

                var nueva = LineaSolicitudTransferencia.Crear(cab.Id, pres, item.Cantidad);
                if (nueva.IsFailure)
                {
                    return Result.Failure(nueva.Error);
                }

                var libre = await disponibilidad.Handle(new(cab.SucursalOrigenId, pres.Id), cancellationToken);
                if (libre.IsFailure)
                {
                    return Result.Failure(libre.Error, libre.StatusCode);
                }

                var propias = anteriores.Where(linea => linea.ProductoId == pres.ProductoId && linea.ReservaHasta > ahora).Sum(linea => linea.CantidadAceptada * linea.UnidadesPorPresentacion);
                usado[pres.ProductoId] = usado.GetValueOrDefault(pres.ProductoId) + (item.Cantidad * pres.CantidadUnidadesBase);
                if (usado[pres.ProductoId] > libre.Value!.DisponibleBase + propias)
                {
                    return Result.Failure(Error.Validation("Transferencia.StockInsuficiente", "Not enough available stock."));
                }

                _ = context.LineasSolicitudTransferencia.Add(nueva.Value!);
            }
            foreach (var anterior in anteriores)
            {
                anterior.LiberarReserva();
            }

            context.LineasSolicitudTransferencia.RemoveRange(anteriores);
        }
        _ = await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
