using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;

namespace SOFIA.Application.Compras.Common;

public static class OrdenCompraNumeracion
{
    // Must run inside a transaction: the company row stays locked so two orders never take the same number
    public static async Task<int> SiguienteAsync(IApplicationDbContext context, Guid empresaId, CancellationToken cancellationToken)
    {
        await context.BloquearEmpresaAsync(empresaId, cancellationToken);
        var ultimo = await context.OrdenesCompra
            .IgnoreQueryFilters([QueryFilters.SoftDelete])
            .MaxAsync(o => (int?)o.Numero, cancellationToken) ?? 0;
        return ultimo + 1;
    }
}
