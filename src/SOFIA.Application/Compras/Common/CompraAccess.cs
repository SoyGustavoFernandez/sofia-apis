using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Compras.Common;

public static class CompraAccess
{
    public static Error NoEncontrada => Error.NotFound("OrdenCompra.NotFound", "The purchase order does not exist.");

    public static Error SucursalNoPermitida => Error.Forbidden("OrdenCompra.Sucursal.NoPermitida", "You are not allowed to operate on this branch's orders.");

    // An order is only visible to accounts that can operate its branch
    public static async Task<Result<OrdenCompra>> CargarAsync(
        IQueryable<OrdenCompra> ordenes, ISucursalAccess sucursalAccess, Guid id, CancellationToken cancellationToken)
    {
        var orden = await ordenes.FirstOrDefaultAsync(o => o.Id == id, cancellationToken);
        if (orden is null)
        {
            return Result.Failure<OrdenCompra>(NoEncontrada, 404);
        }

        return await sucursalAccess.CanAccessAsync(orden.SucursalId, cancellationToken)
            ? Result.Success(orden)
            : Result.Failure<OrdenCompra>(SucursalNoPermitida, 403);
    }
}
