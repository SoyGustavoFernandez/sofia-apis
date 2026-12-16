using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Extensions;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Domain.Common;
using SOFIA.Domain.Enums;

namespace SOFIA.Application.DIGEMID.Commands.AislarLoteCuarentena;

public class AislarLoteCuarentenaCommandHandler(IApplicationDbContext dbContext, ICurrentUser currentUser) : IRequestHandler<AislarLoteCuarentenaCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(AislarLoteCuarentenaCommand request, CancellationToken cancellationToken)
    {
        // DIGEMID record: who isolated the batch and where comes from the session, never from the request
        var sucursalResult = currentUser.GetSucursalId();
        if (sucursalResult.IsFailure)
        {
            return Result.Failure<Guid>(sucursalResult.Error);
        }

        var empleadoResult = currentUser.GetEmpleadoId();
        if (empleadoResult.IsFailure)
        {
            return Result.Failure<Guid>(empleadoResult.Error);
        }

        // Tenant-filtered lookups: an id from another company must not be stored as a reference
        if (!await dbContext.LotesInventario.AnyAsync(l => l.Id == request.LoteId, cancellationToken))
        {
            return Result.Failure<Guid>(Error.NotFound("LoteInventario.NotFound", "The specified batch does not exist."), 404);
        }

        // Only units still on the shelf and not already held can be isolated
        var enStock = await dbContext.LotesEnSucursal
            .Where(i => i.SucursalId == sucursalResult.Value && i.LoteId == request.LoteId)
            .SumAsync(i => i.CantidadFisica, cancellationToken);
        var aislado = await dbContext.DigemidInventarioCuarentena
            .Where(q => q.SucursalId == sucursalResult.Value && q.LoteId == request.LoteId && q.DetalleDevId == null
                        && q.EstadoResolucion == EstadoResolucionCuarentena.Retenido && !q.IsDeleted)
            .SumAsync(q => q.CantidadAislada, cancellationToken);

        if (request.CantidadAislada > enStock - aislado)
        {
            return Result.Failure<Guid>(Error.Conflict("DigemidInventarioCuarentena.Cantidad.SinStock", "The branch does not have that many units of the batch left to isolate."), 409);
        }

        var createResult = Domain.Entities.DigemidInventarioCuarentena.Create(sucursalResult.Value, request.LoteId, null, request.CantidadAislada, request.MotivoAislamiento, EstadoResolucionCuarentena.Retenido, empleadoResult.Value);
        if (createResult.IsFailure)
        {
            return Result.Failure<Guid>(createResult.Error);
        }

        var entity = createResult.Value!;
        _ = dbContext.DigemidInventarioCuarentena.Add(entity);
        _ = await dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success(entity.Id);
    }
}
