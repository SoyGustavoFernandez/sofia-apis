using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Domain.Common;

namespace SOFIA.Application.Delivery.Common;

public static class DespachoSucursal
{
    // A dispatch belongs to the branch of its sale; only users allowed on that branch may change or delete it
    public static async Task<Error?> ValidateAccessAsync(IApplicationDbContext context, ISucursalAccess sucursalAccess, Guid ventaId, CancellationToken cancellationToken)
    {
        var sucursalId = await context.Ventas
            .Where(v => v.Id == ventaId)
            .Select(v => v.SucursalId)
            .FirstOrDefaultAsync(cancellationToken);

        return await sucursalAccess.CanAccessAsync(sucursalId, cancellationToken)
            ? null
            : Error.Forbidden("Delivery.Despacho.SucursalNoPermitida", "You are not allowed to operate on this branch's dispatches.");
    }
}
