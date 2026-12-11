using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Domain.Enums;

namespace SOFIA.Application.Inventarios.Common;

public static class CuarentenaLote
{
    // A lot held in quarantine cannot be sold, transferred, consumed as an input or administered
    public static Task<bool> EstaRetenidoAsync(IApplicationDbContext context, Guid loteId, CancellationToken cancellationToken) =>
        context.DigemidInventarioCuarentena
            .AnyAsync(q => q.LoteId == loteId && q.EstadoResolucion == EstadoResolucionCuarentena.Retenido && !q.IsDeleted, cancellationToken);
}
