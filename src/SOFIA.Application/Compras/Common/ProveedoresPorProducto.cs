using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Compras.Queries;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Compras.Common;

public static class ProveedoresPorProducto
{
    // Suppliers with a current price, proven ones first by score and then price; those without history go last
    public static async Task<Dictionary<Guid, List<ProveedorSugeridoDto>>> ObtenerAsync(
        IApplicationDbContext context, List<Guid> productoIds, CancellationToken cancellationToken)
    {
        var ahora = DateTime.UtcNow;

        var precios = await context.HistorialPreciosProveedor.AsNoTracking()
            .Where(h => productoIds.Contains(h.ProductoId)
                     && h.FechaInicioVigencia <= ahora && (h.FechaFinVigencia == null || h.FechaFinVigencia >= ahora))
            .Join(context.Proveedores, h => h.ProveedorId, p => p.Id,
                (h, p) => new { h.ProductoId, h.FechaInicioVigencia, h.CostoPorUnidadBase, h.CantidadMinCompra, p.Id, p.RazonSocial, p.TasaCumplimiento })
            .ToListAsync(cancellationToken);

        var proveedorIds = precios.Select(p => p.Id).Distinct().ToList();
        var conHistorial = (await context.OrdenesCompra
            .Where(o => proveedorIds.Contains(o.ProveedorId) && OrdenCompra.EstadosCalificables.Contains(o.Estado))
            .Select(o => o.ProveedorId)
            .Distinct()
            .ToListAsync(cancellationToken)).ToHashSet();

        return precios
            .GroupBy(p => p.ProductoId)
            .ToDictionary(g => g.Key, g => g
                .GroupBy(p => p.Id)
                .Select(x => x.OrderByDescending(p => p.FechaInicioVigencia).First())
                .Select(p => new ProveedorSugeridoDto(p.Id, p.RazonSocial, p.CostoPorUnidadBase,
                    conHistorial.Contains(p.Id) ? p.TasaCumplimiento : null, p.CantidadMinCompra))
                .OrderByDescending(s => s.Cumplimiento.HasValue)
                .ThenByDescending(s => s.Cumplimiento)
                .ThenBy(s => s.CostoPorUnidadBase)
                .ThenBy(s => s.RazonSocial, StringComparer.Ordinal)
                .ToList());
    }
}
