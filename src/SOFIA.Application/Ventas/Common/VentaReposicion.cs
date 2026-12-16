using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Ventas.Common;

public static class VentaReposicion
{
    // Puts a voided sale's units back on the branch shelf and frees its billed appointments
    public static async Task ReponerAsync(IApplicationDbContext context, Venta venta, CancellationToken cancellationToken)
    {
        foreach (var detalle in venta.Detalles)
        {
            var inventario = await context.LotesEnSucursal
                .FirstOrDefaultAsync(x => x.LoteId == detalle.LoteId && x.SucursalId == venta.SucursalId, cancellationToken);

            inventario?.UpdateStock(inventario.CantidadFisica + detalle.CantidadVendida);
        }

        var citas = await context.CitasServicio.Where(c => c.VentaId == venta.Id).ToListAsync(cancellationToken);
        citas.ForEach(c => c.AnularCobro());
    }
}
