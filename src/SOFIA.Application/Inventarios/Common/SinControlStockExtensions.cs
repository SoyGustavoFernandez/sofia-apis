using SOFIA.Application.Common.Interfaces;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;

namespace SOFIA.Application.Inventarios.Common;

public static class SinControlStockExtensions
{
    // A placeholder lot covers its product only until real lots exist, and never a controlled product
    public static IQueryable<InventarioSucursal> WhereSinControlVigente(this IQueryable<InventarioSucursal> source, IApplicationDbContext context) =>
        source.Where(x => !x.Lote!.SinControlStock
            || (!context.LotesInventario.Any(l => l.ProductoId == x.Lote.ProductoId && !l.SinControlStock && !l.IsDeleted)
                && (x.Lote.Producto!.CondicionVenta == CondicionVenta.VentaLibreOTC || x.Lote.Producto.CondicionVenta == CondicionVenta.RecetaSimple)));
}
