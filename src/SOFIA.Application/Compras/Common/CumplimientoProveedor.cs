using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Compras.Common;

public static class CumplimientoProveedor
{
    // Extra units never raise the score, and it is rounded down so a shortfall can never read as 100
    public static decimal Calcular(IEnumerable<(decimal Pedida, decimal Recibida)> lineas)
    {
        decimal pedida = 0, recibida = 0;
        foreach (var (Pedida, Recibida) in lineas)
        {
            pedida += Pedida;
            recibida += Math.Min(Recibida, Pedida);
        }

        return pedida == 0 ? 100m : Math.Floor(recibida * 10_000m / pedida) / 100m;
    }

    // Call after the closing order has been saved, inside the same transaction
    public static async Task RecalcularAsync(IApplicationDbContext context, Guid proveedorId, CancellationToken cancellationToken)
    {
        var proveedor = await context.Proveedores.AsTracking().FirstOrDefaultAsync(p => p.Id == proveedorId, cancellationToken);
        if (proveedor is null)
        {
            return;
        }

        var lineas = await context.OrdenesCompra
            .Where(o => o.ProveedorId == proveedorId && OrdenCompra.EstadosCalificables.Contains(o.Estado))
            .SelectMany(o => o.Detalles)
            .Select(d => new { d.Cantidad, d.CantidadRecibida })
            .ToListAsync(cancellationToken);

        proveedor.ActualizarCumplimiento(Calcular(lineas.Select(l => (l.Cantidad, l.CantidadRecibida))));
        _ = await context.SaveChangesAsync(cancellationToken);
    }
}
