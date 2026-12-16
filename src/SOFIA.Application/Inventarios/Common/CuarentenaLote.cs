using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Domain.Enums;

namespace SOFIA.Application.Inventarios.Common;

public static class CuarentenaLote
{
    // A held lot cannot be sold, moved or used; return-line records do not hold it, their units already left stock
    public static Task<bool> EstaRetenidoAsync(IApplicationDbContext context, Guid loteId, CancellationToken cancellationToken) =>
        context.DigemidInventarioCuarentena
            .AnyAsync(q => q.LoteId == loteId && q.DetalleDevId == null && q.EstadoResolucion == EstadoResolucionCuarentena.Retenido && !q.IsDeleted, cancellationToken);
}
