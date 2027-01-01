using MediatR;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Compras.Common;
using SOFIA.Domain.Common;

namespace SOFIA.Application.Compras.Queries;

// Quantities are in base units; the presentation is the one the order would be placed in
public record ProductoPorReponerDto(
    Guid ProductoId, string ProductoNombre, string Unidad, decimal Stock, decimal Minimo, decimal Vendido30Dias, decimal Pendiente,
    decimal CantidadSugerida, Guid? PresentacionId, string? PresentacionDescripcion, decimal FactorUnidadBase,
    Guid? ProveedorId, string? ProveedorNombre, decimal? Cumplimiento);

public record GetPorReponerQuery(Guid SucursalId) : IRequest<Result<List<ProductoPorReponerDto>>>;

public class GetPorReponerHandler(IApplicationDbContext context, ISucursalAccess sucursalAccess)
    : IRequestHandler<GetPorReponerQuery, Result<List<ProductoPorReponerDto>>>
{
    public async Task<Result<List<ProductoPorReponerDto>>> Handle(GetPorReponerQuery request, CancellationToken cancellationToken) =>
        await sucursalAccess.CanAccessAsync(request.SucursalId, cancellationToken)
            ? Result.Success(await Reposicion.CalcularAsync(context, request.SucursalId, cancellationToken))
            : Result.Failure<List<ProductoPorReponerDto>>(CompraAccess.SucursalNoPermitida, 403);
}
