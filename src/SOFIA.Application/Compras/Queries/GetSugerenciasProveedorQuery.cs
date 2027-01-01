using MediatR;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Compras.Common;
using SOFIA.Domain.Common;

namespace SOFIA.Application.Compras.Queries;

public record ProveedorSugeridoDto(Guid ProveedorId, string RazonSocial, decimal CostoPorUnidadBase, decimal? Cumplimiento, int CantidadMinCompra = 1);

public record SugerenciaProductoDto(Guid ProductoId, List<ProveedorSugeridoDto> Proveedores);

public record GetSugerenciasProveedorQuery(List<Guid> ProductoIds) : IRequest<Result<List<SugerenciaProductoDto>>>;

public class GetSugerenciasProveedorHandler(IApplicationDbContext context)
    : IRequestHandler<GetSugerenciasProveedorQuery, Result<List<SugerenciaProductoDto>>>
{
    private const int MaximoProductos = 200;

    public async Task<Result<List<SugerenciaProductoDto>>> Handle(GetSugerenciasProveedorQuery request, CancellationToken cancellationToken)
    {
        var productoIds = request.ProductoIds.Distinct().Take(MaximoProductos).ToList();
        var porProducto = await ProveedoresPorProducto.ObtenerAsync(context, productoIds, cancellationToken);

        return Result.Success(productoIds.Select(id => new SugerenciaProductoDto(id, porProducto.GetValueOrDefault(id) ?? [])).ToList());
    }
}
