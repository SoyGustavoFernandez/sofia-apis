using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Application.Compras.Common;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;

namespace SOFIA.Application.Compras.Queries;

public record OrdenCompraResumenDto(
    Guid Id, string Numero, Guid SucursalId, string SucursalNombre, Guid ProveedorId, string ProveedorNombre,
    string Estado, DateTimeOffset Fecha, DateOnly? FechaEntregaEsperada, decimal TotalEsperado);

public record OrdenCompraLineaDto(
    Guid Id, Guid ProductoId, string ProductoNombre, Guid? PresentacionId, string UnidadDescripcion, decimal FactorUnidadBase,
    decimal Cantidad, decimal CantidadRecibida, decimal CostoUnitario);

public record RecepcionLineaDto(Guid DetalleId, string ProductoNombre, string NumeroLote, DateTimeOffset FechaCaducidad, decimal Cantidad, decimal CostoUnitario);

public record RecepcionDto(Guid Id, string? Documento, DateTimeOffset Fecha, List<RecepcionLineaDto> Lineas);

public record OrdenCompraDto(
    Guid Id, string Numero, Guid SucursalId, string SucursalNombre, Guid ProveedorId, string ProveedorNombre,
    string Estado, DateTimeOffset Fecha, DateOnly? FechaEntregaEsperada, DateTimeOffset? FechaEnvio, DateTimeOffset? FechaCierre,
    string? Notas, decimal TotalEsperado, List<OrdenCompraLineaDto> Lineas, List<RecepcionDto> Recepciones);

public record GetOrdenesCompraQuery : IRequest<Result<PaginatedList<OrdenCompraResumenDto>>>
{
    public string? Estado { get; init; }
    public Guid? ProveedorId { get; init; }
    public Guid? SucursalId { get; init; }
    public int PageNumber { get; init; } = 1;
    public int PageSize { get; init; } = 10;
}

public record GetOrdenCompraByIdQuery(Guid Id) : IRequest<Result<OrdenCompraDto>>;

public class GetOrdenesCompraHandler(IApplicationDbContext context, ISucursalAccess sucursalAccess)
    : IRequestHandler<GetOrdenesCompraQuery, Result<PaginatedList<OrdenCompraResumenDto>>>
{
    public async Task<Result<PaginatedList<OrdenCompraResumenDto>>> Handle(GetOrdenesCompraQuery request, CancellationToken cancellationToken)
    {
        var query = context.OrdenesCompra.AsNoTracking();

        var permitidas = await sucursalAccess.GetAllowedSucursalesAsync(cancellationToken);
        if (permitidas is not null)
        {
            query = query.Where(o => permitidas.Contains(o.SucursalId));
        }

        if (Enum.TryParse<EstadoOrdenCompra>(request.Estado, true, out var estado))
        {
            query = query.Where(o => o.Estado == estado);
        }

        if (request.ProveedorId.HasValue)
        {
            query = query.Where(o => o.ProveedorId == request.ProveedorId);
        }

        if (request.SucursalId.HasValue)
        {
            query = query.Where(o => o.SucursalId == request.SucursalId);
        }

        // Names are read ignoring soft delete so an old order never loses its branch or supplier
        var pagina = await PaginatedList<Fila>.CreateAsync(
            query.OrderByDescending(o => o.Numero).Select(o => new Fila(
                o.Id, o.Numero, o.SucursalId, o.ProveedorId, o.Estado, o.CreatedAt, o.FechaEntregaEsperada,
                o.Detalles.Sum(d => d.Cantidad * d.FactorUnidadBase * d.CostoUnitarioBaseEsperado))),
            request.PageNumber,
            request.PageSize);

        var (sucursales, proveedores) = await NombresAsync(
            context, [.. pagina.Items.Select(f => f.SucursalId)], [.. pagina.Items.Select(f => f.ProveedorId)], cancellationToken);

        var items = pagina.Items.Select(f => new OrdenCompraResumenDto(
            f.Id, OrdenCompra.FormatearNumero(f.Numero), f.SucursalId, sucursales.GetValueOrDefault(f.SucursalId, string.Empty),
            f.ProveedorId, proveedores.GetValueOrDefault(f.ProveedorId, string.Empty), f.Estado.ToString(), f.CreatedAt,
            f.FechaEntregaEsperada, Math.Round(f.Total, 2, MidpointRounding.AwayFromZero))).ToList();

        return Result.Success(new PaginatedList<OrdenCompraResumenDto>(items, pagina.TotalCount, pagina.PageNumber, request.PageSize));
    }

    private sealed record Fila(
        Guid Id, int Numero, Guid SucursalId, Guid ProveedorId, EstadoOrdenCompra Estado, DateTimeOffset CreatedAt,
        DateOnly? FechaEntregaEsperada, decimal Total);

    internal static async Task<(Dictionary<Guid, string> Sucursales, Dictionary<Guid, string> Proveedores)> NombresAsync(
        IApplicationDbContext context, List<Guid> sucursalIds, List<Guid> proveedorIds, CancellationToken cancellationToken)
    {
        var sucursales = await context.Sucursales.IgnoreQueryFilters([QueryFilters.SoftDelete])
            .Where(s => sucursalIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.Nombre, cancellationToken);
        var proveedores = await context.Proveedores.IgnoreQueryFilters([QueryFilters.SoftDelete])
            .Where(p => proveedorIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.RazonSocial, cancellationToken);
        return (sucursales, proveedores);
    }
}

public class GetOrdenCompraByIdHandler(IApplicationDbContext context, ISucursalAccess sucursalAccess)
    : IRequestHandler<GetOrdenCompraByIdQuery, Result<OrdenCompraDto>>
{
    public async Task<Result<OrdenCompraDto>> Handle(GetOrdenCompraByIdQuery request, CancellationToken cancellationToken)
    {
        var cargada = await CompraAccess.CargarAsync(
            context.OrdenesCompra.AsNoTracking().Include(o => o.Detalles).Include(o => o.Recepciones).ThenInclude(r => r.Detalles),
            sucursalAccess, request.Id, cancellationToken);
        if (cargada.IsFailure)
        {
            return Result.Failure<OrdenCompraDto>(cargada.Error, cargada.StatusCode);
        }

        var orden = cargada.Value!;
        var (sucursales, proveedores) = await GetOrdenesCompraHandler.NombresAsync(
            context, [orden.SucursalId], [orden.ProveedorId], cancellationToken);

        var loteIds = orden.Recepciones.SelectMany(r => r.Detalles).Select(d => d.LoteId).Distinct().ToList();
        var lotes = await context.LotesInventario.IgnoreQueryFilters([QueryFilters.SoftDelete])
            .Where(l => loteIds.Contains(l.Id))
            .ToDictionaryAsync(l => l.Id, cancellationToken);

        var detalles = orden.Detalles.ToDictionary(d => d.Id);
        var lineas = orden.Detalles.OrderBy(d => d.ProductoNombre).Select(d => new OrdenCompraLineaDto(
            d.Id, d.ProductoId, d.ProductoNombre, d.PresentacionId, d.UnidadDescripcion, d.FactorUnidadBase,
            d.Cantidad, d.CantidadRecibida, d.CostoUnitarioBaseEsperado * d.FactorUnidadBase)).ToList();

        var recepciones = orden.Recepciones.OrderBy(r => r.Fecha).Select(r => new RecepcionDto(r.Id, r.Documento, r.Fecha,
            [.. r.Detalles.Select(d => new RecepcionLineaDto(
                d.OrdenDetalleId, detalles[d.OrdenDetalleId].ProductoNombre, lotes[d.LoteId].NumeroLoteMfr, lotes[d.LoteId].FechaCaducidad,
                d.Cantidad, d.CostoUnitarioBase * detalles[d.OrdenDetalleId].FactorUnidadBase))])).ToList();

        var total = orden.Detalles.Sum(d => d.Cantidad * d.FactorUnidadBase * d.CostoUnitarioBaseEsperado);

        return Result.Success(new OrdenCompraDto(
            orden.Id, OrdenCompra.FormatearNumero(orden.Numero), orden.SucursalId, sucursales.GetValueOrDefault(orden.SucursalId, string.Empty),
            orden.ProveedorId, proveedores.GetValueOrDefault(orden.ProveedorId, string.Empty), orden.Estado.ToString(), orden.CreatedAt,
            orden.FechaEntregaEsperada, orden.FechaEnvio, orden.FechaCierre, orden.Notas,
            Math.Round(total, 2, MidpointRounding.AwayFromZero), lineas, recepciones));
    }
}
