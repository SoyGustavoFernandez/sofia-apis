using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Compras.Common;

// What each received line can still send back: what arrived minus what was returned, and never more than the shelf holds
public record DevolvibleDto(
    Guid RecepcionDetalleId, Guid LoteId, string ProductoNombre, string NumeroLote, DateTimeOffset FechaCaducidad,
    decimal Recibido, decimal Devuelto, decimal Stock, decimal Disponible, decimal CostoUnitarioBase);

public static class Devolvibles
{
    // The order must come with its lines, receptions and reception lines
    public static async Task<List<DevolvibleDto>> CalcularAsync(IApplicationDbContext context, OrdenCompra orden, CancellationToken cancellationToken)
    {
        var recibidas = orden.Recepciones.SelectMany(r => r.Detalles).ToList();
        var loteIds = recibidas.Select(d => d.LoteId).Distinct().ToList();
        var detalleIds = recibidas.Select(d => d.Id).ToList();

        var lotes = await context.LotesInventario.AsNoTracking().IgnoreQueryFilters([QueryFilters.SoftDelete])
            .Where(l => loteIds.Contains(l.Id)).ToDictionaryAsync(l => l.Id, cancellationToken);
        var stock = await context.LotesEnSucursal.AsNoTracking()
            .Where(x => x.SucursalId == orden.SucursalId && loteIds.Contains(x.LoteId))
            .ToDictionaryAsync(x => x.LoteId, x => x.CantidadFisica, cancellationToken);
        var devueltos = await context.DevolucionesProveedor.AsNoTracking()
            .Where(d => d.OrdenId == orden.Id)
            .SelectMany(d => d.Detalles)
            .Where(d => detalleIds.Contains(d.RecepcionDetalleId))
            .GroupBy(d => d.RecepcionDetalleId)
            .Select(g => new { Id = g.Key, Total = g.Sum(d => d.CantidadBase) })
            .ToDictionaryAsync(x => x.Id, x => x.Total, cancellationToken);
        var productos = orden.Detalles.ToDictionary(d => d.Id, d => d.ProductoNombre);

        return [.. recibidas
            .Select(d =>
            {
                var devuelto = devueltos.GetValueOrDefault(d.Id);
                var enStock = stock.GetValueOrDefault(d.LoteId);
                return new DevolvibleDto(
                    d.Id, d.LoteId, productos[d.OrdenDetalleId], lotes[d.LoteId].NumeroLoteMfr, lotes[d.LoteId].FechaCaducidad,
                    d.CantidadBase, devuelto, enStock, Math.Max(Math.Min(d.CantidadBase - devuelto, enStock), 0), d.CostoUnitarioBase);
            })
            .OrderBy(d => d.ProductoNombre, StringComparer.Ordinal)
            .ThenBy(d => d.FechaCaducidad)];
    }
}
