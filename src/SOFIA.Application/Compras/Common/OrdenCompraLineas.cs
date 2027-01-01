using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Compras.Common;

// Quantity and cost are expressed in the ordered unit; a missing presentation means the base unit
public record LineaOrdenInput(Guid ProductoId, Guid? PresentacionId, decimal Cantidad, decimal? CostoUnitario = null);

public static class OrdenCompraLineas
{
    public static async Task<Result<IReadOnlyList<LineaOrdenCompra>>> ResolverAsync(
        IApplicationDbContext context, Guid sucursalId, Guid proveedorId, IReadOnlyList<LineaOrdenInput> inputs, CancellationToken cancellationToken)
    {
        if (!await context.Sucursales.AnyAsync(s => s.Id == sucursalId, cancellationToken))
        {
            return Fallo(Error.NotFound("Sucursal.NotFound", "The specified branch does not exist."), 404);
        }

        if (!await context.Proveedores.AnyAsync(p => p.Id == proveedorId, cancellationToken))
        {
            return Fallo(Error.NotFound("Proveedor.NotFound", "The specified supplier does not exist."), 404);
        }

        var productoIds = inputs.Select(l => l.ProductoId).ToList();
        var productos = await context.Medicamentos
            .Where(m => productoIds.Contains(m.Id))
            .Select(m => new { m.Id, m.NombreComercial, Unidad = m.UnidadBase!.Descripcion })
            .ToDictionaryAsync(m => m.Id, cancellationToken);

        var presentacionIds = inputs.Where(l => l.PresentacionId.HasValue).Select(l => l.PresentacionId!.Value).ToList();
        var presentaciones = await context.PresentacionesVenta
            .Where(p => presentacionIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, cancellationToken);

        var ahora = DateTime.UtcNow;
        var precios = await context.HistorialPreciosProveedor
            .Where(h => h.ProveedorId == proveedorId && productoIds.Contains(h.ProductoId)
                     && h.FechaInicioVigencia <= ahora && (h.FechaFinVigencia == null || h.FechaFinVigencia >= ahora))
            .OrderBy(h => h.FechaInicioVigencia)
            .Select(h => new { h.ProductoId, h.CostoPorUnidadBase })
            .ToListAsync(cancellationToken);
        var costos = precios.GroupBy(p => p.ProductoId).ToDictionary(g => g.Key, g => g.Last().CostoPorUnidadBase);

        var lineas = new List<LineaOrdenCompra>(inputs.Count);
        foreach (var input in inputs)
        {
            if (!productos.TryGetValue(input.ProductoId, out var producto))
            {
                return Fallo(Error.NotFound("Medicamento.NotFound", "A product of the order does not exist."), 404);
            }

            var factor = 1m;
            var unidad = producto.Unidad;
            if (input.PresentacionId is { } presentacionId)
            {
                if (!presentaciones.TryGetValue(presentacionId, out var presentacion) || presentacion.ProductoId != input.ProductoId)
                {
                    return Fallo(Error.Validation("OrdenCompra.Presentacion.Invalida", "The presentation does not belong to the product."), 400);
                }

                factor = presentacion.CantidadUnidadesBase;
                unidad = presentacion.Descripcion;
            }

            var costoBase = input.CostoUnitario.HasValue
                ? Math.Round(input.CostoUnitario.Value / factor, 4, MidpointRounding.AwayFromZero)
                : costos.GetValueOrDefault(input.ProductoId);

            lineas.Add(new LineaOrdenCompra(input.ProductoId, producto.NombreComercial, input.PresentacionId, unidad, factor, input.Cantidad, costoBase));
        }

        return Result.Success<IReadOnlyList<LineaOrdenCompra>>(lineas);
    }

    private static Result<IReadOnlyList<LineaOrdenCompra>> Fallo(Error error, int status) =>
        Result.Failure<IReadOnlyList<LineaOrdenCompra>>(error, status);
}
