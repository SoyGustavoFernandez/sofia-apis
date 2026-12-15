using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Extensions;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;

namespace SOFIA.Application.Transferencias.Commands.CancelarTransferencia;

public class CancelarTransferenciaCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser) : IRequestHandler<CancelarTransferenciaCommand, Result>
{
    public async Task<Result> Handle(CancelarTransferenciaCommand request, CancellationToken cancellationToken)
    {
        var transferencia = await context.Transferencias
            .Include(t => t.Detalles)
            .FirstOrDefaultAsync(t => t.Id == request.Id && !t.IsDeleted, cancellationToken);

        if (transferencia == null)
        {
            return Result.Failure(Error.NotFound("Transferencia.NotFound", $"The transfer with ID {request.Id} does not exist."), 404);
        }

        var sucursalResult = currentUser.GetSucursalId();
        if (sucursalResult.IsFailure)
        {
            return Result.Failure(sucursalResult.Error);
        }

        if (sucursalResult.Value != transferencia.SucursalOrigenId && sucursalResult.Value != transferencia.SucursalDestinoId)
        {
            return Result.Failure(Error.Forbidden("Transferencia.Forbidden", "Only participating branches may change this transfer."), 403);
        }

        var resultado = request.CerrarDiferencia ? transferencia.CerrarDiferencia(sucursalResult.Value, request.Motivo) : transferencia.Cancelar(request.Motivo);
        if (resultado.IsFailure)
        {
            return resultado;
        }

        if (request.CerrarDiferencia)
        {
            var devolucion = await DevolverFaltanteAsync(transferencia, cancellationToken);
            if (devolucion.IsFailure)
            {
                return devolucion;
            }
        }

        var lineas = await context.LineasSolicitudTransferencia.Where(linea => linea.TransferenciaId == transferencia.Id && linea.ReservaHasta != null).ToListAsync(cancellationToken);
        foreach (var linea in lineas)
        {
            linea.LiberarReserva();
        }

        _ = await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    // Units that never arrived go back to the branch that sent them, saved together with the closing
    private async Task<Result> DevolverFaltanteAsync(Transferencia transferencia, CancellationToken cancellationToken)
    {
        foreach (var detalle in transferencia.Detalles)
        {
            var faltante = detalle.CantidadEnviada - (detalle.CantidadRecibida ?? 0);
            if (faltante <= 0)
            {
                continue;
            }

            var inventario = await context.LotesEnSucursal
                .FirstOrDefaultAsync(x => x.LoteId == detalle.LoteId && x.SucursalId == transferencia.SucursalOrigenId, cancellationToken);
            if (inventario != null)
            {
                inventario.AddStock(faltante);
                continue;
            }

            var nuevo = InventarioSucursal.Create(transferencia.SucursalOrigenId, detalle.LoteId, faltante);
            if (nuevo.IsFailure)
            {
                return Result.Failure(nuevo.Error);
            }

            _ = context.LotesEnSucursal.Add(nuevo.Value!);
        }

        return Result.Success();
    }
}
