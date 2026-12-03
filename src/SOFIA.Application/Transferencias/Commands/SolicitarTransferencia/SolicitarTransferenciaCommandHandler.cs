using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Extensions;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Transferencias.Queries.GetDisponibilidadTransferencia;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Transferencias.Commands.SolicitarTransferencia;

public sealed class SolicitarTransferenciaCommandHandler(IApplicationDbContext context, ICurrentUser currentUser, IRequestHandler<GetDisponibilidadTransferenciaQuery, Result<DisponibilidadTransferenciaDto>> disponibilidad)
    : IRequestHandler<SolicitarTransferenciaCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(SolicitarTransferenciaCommand request, CancellationToken cancellationToken)
    {
        var sucursal = currentUser.GetSucursalId();
        var empleado = currentUser.GetEmpleadoId();
        if (sucursal.IsFailure || empleado.IsFailure)
        {
            return Result.Failure<Guid>(sucursal.IsFailure ? sucursal.Error : empleado.Error);
        }

        if (!await context.Sucursales.AnyAsync(sede => sede.Id == request.ContraparteId, cancellationToken))
        {
            return Result.Failure<Guid>(Error.NotFound("Transferencia.SucursalDestinoNotFound", "Branch not found."), 404);
        }

        var origen = request.EsPedido ? request.ContraparteId : sucursal.Value;
        var destino = request.EsPedido ? sucursal.Value : request.ContraparteId;
        var cabecera = Transferencia.Solicitar(origen, destino, sucursal.Value, empleado.Value, DateTimeOffset.UtcNow);
        if (cabecera.IsFailure)
        {
            return Result.Failure<Guid>(cabecera.Error);
        }

        var lineas = new List<LineaSolicitudTransferencia>();
        var usado = new Dictionary<Guid, decimal>();
        foreach (var item in request.Lineas)
        {
            var linea = await LineaSolicitudFactory.CrearAsync(context, cabecera.Value!.Id, item, cancellationToken);
            if (linea.IsFailure)
            {
                return Result.Failure<Guid>(linea.Error, linea.Error.Code.EndsWith("NotFound", StringComparison.Ordinal) ? 404 : 400);
            }

            var disponible = await disponibilidad.Handle(new(origen, item.ProductoId, item.PresentacionId), cancellationToken);
            if (disponible.IsFailure)
            {
                return Result.Failure<Guid>(disponible.Error, disponible.StatusCode);
            }

            usado[item.ProductoId] = usado.GetValueOrDefault(item.ProductoId) + (item.Cantidad * linea.Value!.UnidadesPorPresentacion);
            if (usado[item.ProductoId] > disponible.Value!.DisponibleBase)
            {
                return Result.Failure<Guid>(Error.Validation("Transferencia.StockInsuficiente", "Not enough available stock."));
            }

            lineas.Add(linea.Value!);
        }
        _ = context.Transferencias.Add(cabecera.Value!);
        context.LineasSolicitudTransferencia.AddRange(lineas);
        _ = await context.SaveChangesAsync(cancellationToken);
        return Result.Success(cabecera.Value!.Id, 201);
    }
}
