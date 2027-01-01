using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Compras.Queries;

public record ProveedorSugeridoDto(Guid ProveedorId, string RazonSocial, decimal CostoPorUnidadBase, decimal? Cumplimiento);

public record SugerenciaProductoDto(Guid ProductoId, List<ProveedorSugeridoDto> Proveedores);

public record GetSugerenciasProveedorQuery(List<Guid> ProductoIds) : IRequest<Result<List<SugerenciaProductoDto>>>;

public class GetSugerenciasProveedorHandler(IApplicationDbContext context)
    : IRequestHandler<GetSugerenciasProveedorQuery, Result<List<SugerenciaProductoDto>>>
{
    private const int MaximoProductos = 200;

    public async Task<Result<List<SugerenciaProductoDto>>> Handle(GetSugerenciasProveedorQuery request, CancellationToken cancellationToken)
    {
        var productoIds = request.ProductoIds.Distinct().Take(MaximoProductos).ToList();
        var ahora = DateTime.UtcNow;

        var precios = await context.HistorialPreciosProveedor.AsNoTracking()
            .Where(h => productoIds.Contains(h.ProductoId)
                     && h.FechaInicioVigencia <= ahora && (h.FechaFinVigencia == null || h.FechaFinVigencia >= ahora))
            .Join(context.Proveedores, h => h.ProveedorId, p => p.Id,
                (h, p) => new { h.ProductoId, h.FechaInicioVigencia, h.CostoPorUnidadBase, p.Id, p.RazonSocial, p.TasaCumplimiento })
            .ToListAsync(cancellationToken);

        var proveedorIds = precios.Select(p => p.Id).Distinct().ToList();
        var conHistorial = (await context.OrdenesCompra
            .Where(o => proveedorIds.Contains(o.ProveedorId) && OrdenCompra.EstadosCalificables.Contains(o.Estado))
            .Select(o => o.ProveedorId)
            .Distinct()
            .ToListAsync(cancellationToken)).ToHashSet();

        var sugerencias = productoIds.Select(productoId => new SugerenciaProductoDto(productoId,
            [.. precios.Where(p => p.ProductoId == productoId)
                .GroupBy(p => p.Id)
                .Select(g => g.OrderByDescending(p => p.FechaInicioVigencia).First())
                .Select(p => new ProveedorSugeridoDto(p.Id, p.RazonSocial, p.CostoPorUnidadBase,
                    conHistorial.Contains(p.Id) ? p.TasaCumplimiento : null))
                // Proven suppliers first, by score and then price; those without history go last
                .OrderByDescending(s => s.Cumplimiento.HasValue)
                .ThenByDescending(s => s.Cumplimiento)
                .ThenBy(s => s.CostoPorUnidadBase)
                .ThenBy(s => s.RazonSocial, StringComparer.Ordinal)])).ToList();

        return Result.Success(sugerencias);
    }
}
