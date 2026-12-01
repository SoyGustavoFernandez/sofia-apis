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
            return Result.Failure(Error.NotFound("Transferencia.NotFound", $"La transferencia con ID {request.Id} no existe."), 404);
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

        var lineas = await context.LineasSolicitudTransferencia.Where(linea => linea.TransferenciaId == transferencia.Id && linea.ReservaHasta != null).ToListAsync(cancellationToken);
        foreach (var linea in lineas)
        {
            linea.LiberarReserva();
        }

        _ = await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
