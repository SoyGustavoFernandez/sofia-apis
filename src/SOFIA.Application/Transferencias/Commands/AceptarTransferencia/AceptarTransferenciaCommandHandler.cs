using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Extensions;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Transferencias.Queries.GetDisponibilidadTransferencia;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Transferencias.Commands.AceptarTransferencia;

public sealed class AceptarTransferenciaCommandHandler(IApplicationDbContext context, ICurrentUser currentUser, IRequestHandler<GetDisponibilidadTransferenciaQuery, Result<DisponibilidadTransferenciaDto>> disponibilidad)
    : IRequestHandler<AceptarTransferenciaCommand, Result>
{
    public async Task<Result> Handle(AceptarTransferenciaCommand request, CancellationToken cancellationToken)
    {
        var sucursal = currentUser.GetSucursalId();
        if (sucursal.IsFailure)
        {
            return Result.Failure(sucursal.Error);
        }

        var cabecera = await context.Transferencias.Include(cab => cab.Detalles).SingleOrDefaultAsync(cab => cab.Id == request.Id, cancellationToken);
        if (cabecera is null)
        {
            return Result.Failure(Error.NotFound("Transferencia.NotFound", "Transfer not found."), 404);
        }

        var ahora = DateTimeOffset.UtcNow;
        var aceptar = cabecera.Aceptar(sucursal.Value, ahora);
        if (aceptar.IsFailure)
        {
            return aceptar;
        }

        if (cabecera.TransferenciaOriginalId.HasValue)
        {
            if (request.Lineas.Count != 0 || !await SolicitarRetorno.SolicitarRetornoCommandHandler.VerificarStockAsync(context, cabecera, ahora, cancellationToken))
            {
                return Result.Failure(Error.Validation("Transferencia.StockInsuficiente", "The return must include all originally received units."));
            }

            _ = await context.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }
        if (!request.Lineas.Exists(item => item.Cantidad > 0))
        {
            return Result.Failure(Error.Validation("Transferencia.Detalles", "Accept at least one unit."));
        }

        var lineas = await context.LineasSolicitudTransferencia.Where(linea => linea.TransferenciaId == request.Id).ToListAsync(cancellationToken);
        var cantidades = request.Lineas.ToDictionary(item => (item.ProductoId, item.PresentacionId), item => item.Cantidad);
        if (lineas.Count != cantidades.Count || lineas.Any(linea => !cantidades.ContainsKey((linea.ProductoId, linea.PresentacionId))))
        {
            return Result.Failure(Error.Validation("Transferencia.Detalles", "Respond to every requested line."));
        }

        var usado = new Dictionary<Guid, decimal>();
        foreach (var linea in lineas)
        {
            var cantidad = cantidades[(linea.ProductoId, linea.PresentacionId)];
            if (cantidad == 0)
            {
                continue;
            }

            var disponible = await disponibilidad.Handle(new(cabecera.SucursalOrigenId, linea.ProductoId, linea.PresentacionId), cancellationToken);
            if (disponible.IsFailure)
            {
                return Result.Failure(disponible.Error, disponible.StatusCode);
            }

            var reserva = linea.Reservar(cantidad, disponible.Value!.DisponibleBase - usado.GetValueOrDefault(linea.ProductoId), ahora);
            if (reserva.IsFailure)
            {
                return reserva;
            }

            usado[linea.ProductoId] = usado.GetValueOrDefault(linea.ProductoId) + (cantidad * linea.UnidadesPorPresentacion);
        }
        _ = await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
