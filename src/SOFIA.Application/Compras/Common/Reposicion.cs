using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Compras.Queries;
using SOFIA.Application.Inventarios.Common;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;

namespace SOFIA.Application.Compras.Common;

public static class Reposicion
{
    private const int DiasDeVenta = 30;

    // Enough for the larger of twice the minimum and what was sold lately, minus what is on the shelf or on its way
    public static decimal CantidadSugerida(decimal minimo, decimal vendido, decimal stock, decimal pendiente, decimal factor, int cantidadMinima)
    {
        var falta = Math.Max(2 * minimo, vendido) - stock - pendiente;
        if (falta <= 0)
        {
            return 0;
        }

        falta = Math.Max(falta, cantidadMinima);
        return Math.Ceiling(falta / factor) * factor;
    }

    public static async Task<List<ProductoPorReponerDto>> CalcularAsync(
        IApplicationDbContext context, Guid sucursalId, CancellationToken cancellationToken)
    {
        var minimos = await context.StocksMinimos.AsNoTracking()
            .Where(s => s.SucursalId == sucursalId)
            .ToDictionaryAsync(s => s.ProductoId, s => s.Minimo, cancellationToken);

        // Only products this branch has handled, or has a minimum for; the rest of the catalogue is not its concern
        var manejados = await context.LotesEnSucursal.AsNoTracking()
            .Where(x => x.SucursalId == sucursalId && !x.Lote!.SinControlStock)
            .Select(x => x.Lote!.ProductoId)
            .Distinct()
            .ToListAsync(cancellationToken);
        var candidatos = manejados.Union(minimos.Keys).ToList();

        var stock = await context.LotesEnSucursal.AsNoTracking()
            .Where(x => !x.Lote!.SinControlStock && candidatos.Contains(x.Lote.ProductoId))
            .WhereVendibleEnSucursal(context.DigemidInventarioCuarentena, sucursalId, DateTimeOffset.UtcNow)
            .GroupBy(x => x.Lote!.ProductoId)
            .Select(g => new { ProductoId = g.Key, Total = g.Sum(x => x.CantidadFisica) })
            .ToDictionaryAsync(x => x.ProductoId, x => x.Total, cancellationToken);

        var bajos = candidatos
            .Where(id => stock.GetValueOrDefault(id) <= minimos.GetValueOrDefault(id, StockMinimo.PorDefecto))
            .ToList();

        var productos = await context.Medicamentos.AsNoTracking()
            .Where(m => bajos.Contains(m.Id))
            .Select(m => new { m.Id, m.NombreComercial, Unidad = m.UnidadBase!.Descripcion })
            .ToListAsync(cancellationToken);

        // Drafts count too, so generating twice does not order twice
        EstadoOrdenCompra[] abiertas = [EstadoOrdenCompra.Borrador, EstadoOrdenCompra.Enviada, EstadoOrdenCompra.RecibidaParcial];
        var pendientes = await context.OrdenesCompra.AsNoTracking()
            .Where(o => o.SucursalId == sucursalId && abiertas.Contains(o.Estado))
            .SelectMany(o => o.Detalles)
            .Where(d => bajos.Contains(d.ProductoId) && d.Cantidad > d.CantidadRecibida)
            .GroupBy(d => d.ProductoId)
            .Select(g => new { ProductoId = g.Key, Total = g.Sum(d => (d.Cantidad - d.CantidadRecibida) * d.FactorUnidadBase) })
            .ToDictionaryAsync(x => x.ProductoId, x => x.Total, cancellationToken);

        var desde = DateTime.UtcNow.AddDays(-DiasDeVenta);
        var vendidos = await context.DetallesVenta.AsNoTracking()
            .Where(d => d.Venta!.SucursalId == sucursalId && d.Venta.Estado == EstadoVenta.Completada && d.Venta.FechaHoraUtc >= desde
                     && bajos.Contains(d.Lote!.ProductoId))
            .GroupBy(d => d.Lote!.ProductoId)
            .Select(g => new { ProductoId = g.Key, Total = g.Sum(d => d.CantidadVendida) })
            .ToDictionaryAsync(x => x.ProductoId, x => x.Total, cancellationToken);

        var presentaciones = (await context.PresentacionesVenta.AsNoTracking()
                .Where(p => bajos.Contains(p.ProductoId) && p.CantidadUnidadesBase > 1)
                .ToListAsync(cancellationToken))
            .GroupBy(p => p.ProductoId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(p => p.CantidadUnidadesBase).ThenBy(p => p.Descripcion, StringComparer.Ordinal).First());

        var proveedores = await ProveedoresPorProducto.ObtenerAsync(context, bajos, cancellationToken);

        return [.. productos
            .Select(p =>
            {
                var minimo = minimos.GetValueOrDefault(p.Id, StockMinimo.PorDefecto);
                var disponible = stock.GetValueOrDefault(p.Id);
                var pendiente = pendientes.GetValueOrDefault(p.Id);
                var vendido = vendidos.GetValueOrDefault(p.Id);
                var presentacion = presentaciones.GetValueOrDefault(p.Id);
                var proveedor = proveedores.GetValueOrDefault(p.Id)?.FirstOrDefault();
                var sugerida = CantidadSugerida(minimo, vendido, disponible, pendiente, presentacion?.CantidadUnidadesBase ?? 1m, proveedor?.CantidadMinCompra ?? 1);
                return new ProductoPorReponerDto(
                    p.Id, p.NombreComercial, p.Unidad, disponible, minimo, vendido, pendiente, sugerida,
                    presentacion?.Id, presentacion?.Descripcion, presentacion?.CantidadUnidadesBase ?? 1m,
                    proveedor?.ProveedorId, proveedor?.RazonSocial, proveedor?.Cumplimiento);
            })
            // With enough already on its way there is nothing to do
            .Where(p => p.Stock + p.Pendiente <= p.Minimo && p.CantidadSugerida > 0)
            .OrderBy(p => p.Stock)
            .ThenBy(p => p.ProductoNombre, StringComparer.Ordinal)];
    }
}
