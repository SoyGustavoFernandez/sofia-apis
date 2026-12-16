using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Domain.Common;

namespace SOFIA.Application.Proveedores.Commands.ActualizarPrecioProveedor;

public class ActualizarPrecioProveedorCommandHandler(IApplicationDbContext dbContext) : IRequestHandler<ActualizarPrecioProveedorCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(ActualizarPrecioProveedorCommand request, CancellationToken cancellationToken)
    {
        var precio = await dbContext.HistorialPreciosProveedor.FirstOrDefaultAsync(h => h.Id == request.Id, cancellationToken);
        if (precio is null)
        {
            return Result.Failure<Guid>(Error.NotFound("PrecioProveedor.NotFound", "Price was not found."), 404);
        }

        // A closed price is history, only the current one can be corrected
        if (precio.FechaFinVigencia is not null)
        {
            return Result.Failure<Guid>(Error.Conflict("PrecioProveedor.Cerrado", "Only the current price can be edited."), 409);
        }

        var update = precio.Update(
            precio.ProveedorId,
            precio.ProductoId,
            Math.Round(request.CostoPorUnidadBase, 4, MidpointRounding.AwayFromZero),
            precio.FechaInicioVigencia,
            precio.FechaFinVigencia,
            request.LeadTimeDias,
            request.CantidadMinCompra);
        if (update.IsFailure)
        {
            return Result.Failure<Guid>(update.Error);
        }

        _ = await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success(precio.Id);
    }
}
