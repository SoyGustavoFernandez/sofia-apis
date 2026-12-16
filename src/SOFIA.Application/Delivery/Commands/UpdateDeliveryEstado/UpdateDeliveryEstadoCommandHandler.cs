using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Delivery.Common;
using SOFIA.Domain.Common;

namespace SOFIA.Application.Delivery.Commands.UpdateDeliveryEstado;

public class UpdateDeliveryEstadoCommandHandler(IApplicationDbContext dbContext, ISucursalAccess sucursalAccess) : IRequestHandler<UpdateDeliveryEstadoCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(UpdateDeliveryEstadoCommand request, CancellationToken cancellationToken)
    {
        var delivery = await dbContext.DespachosDelivery.FirstOrDefaultAsync(x => x.Id == request.Id, cancellationToken);
        if (delivery == null)
        {
            return Result.Failure<Guid>(Error.NotFound("Delivery", "Delivery order not found."), 404);
        }

        var acceso = await DespachoSucursal.ValidateAccessAsync(dbContext, sucursalAccess, delivery.VentaId, cancellationToken);
        if (acceso is not null)
        {
            return Result.Failure<Guid>(acceso, 403);
        }

        var result = delivery.Update(delivery.PlataformaServicio, delivery.CodigoRastreo, request.NuevoEstado, delivery.DireccionEntrega, delivery.RepartidorNombre, delivery.EvidenciaFotograficaUrl);
        if (result.IsFailure)
        {
            return Result.Failure<Guid>(result.Error);
        }

        _ = await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success(delivery.Id);
    }
}
