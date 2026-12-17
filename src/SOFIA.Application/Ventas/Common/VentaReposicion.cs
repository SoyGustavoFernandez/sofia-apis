using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Ventas.Common;

public static class VentaReposicion
{
    // Puts a voided sale's units back on the branch shelf and frees its billed appointments
    public static async Task<Result> ReponerAsync(IApplicationDbContext context, Venta venta, CancellationToken cancellationToken)
    {
        foreach (var detalle in venta.Detalles)
        {
            var inventario = await context.LotesEnSucursal
                .FirstOrDefaultAsync(x => x.LoteId == detalle.LoteId && x.SucursalId == venta.SucursalId, cancellationToken);

            if (inventario is null)
            {
                return Result.Failure(await StockSucursalErrors.SinRegistroAsync(context, detalle.LoteId, cancellationToken));
            }

            inventario.UpdateStock(inventario.CantidadFisica + detalle.CantidadVendida);
        }

        var citas = await context.CitasServicio.Where(c => c.VentaId == venta.Id).ToListAsync(cancellationToken);
        citas.ForEach(c => c.AnularCobro());

        return Result.Success();
    }
}
