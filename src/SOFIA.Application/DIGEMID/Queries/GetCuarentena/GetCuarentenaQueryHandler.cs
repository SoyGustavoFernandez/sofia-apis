using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Extensions;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.DIGEMID.Queries.GetCuarentena;

public class GetCuarentenaQueryHandler(IApplicationDbContext dbContext, ISucursalAccess sucursalAccess) : IRequestHandler<GetCuarentenaQuery, Result<PaginatedList<CuarentenaResumenDto>>>
{
    public async Task<Result<PaginatedList<CuarentenaResumenDto>>> Handle(GetCuarentenaQuery request, CancellationToken cancellationToken)
    {
        var query = dbContext.DigemidInventarioCuarentena.AsNoTracking().AsQueryable();

        var allowed = await sucursalAccess.GetAllowedSucursalesAsync(cancellationToken);
        query = query.WhereSucursalIn(c => c.SucursalId, allowed);

        if (request.SucursalId.HasValue)
        {
            query = query.Where(c => c.SucursalId == request.SucursalId.Value);
        }
        if (!string.IsNullOrWhiteSpace(request.EstadoResolucion))
        {
            query = query.Where(c => c.EstadoResolucion == request.EstadoResolucion);
        }

        if (!string.IsNullOrWhiteSpace(request.ProductoNombre))
        {
            query = query.Where(c => c.Lote!.Producto!.NombreComercial.Contains(request.ProductoNombre));
        }
        if (!string.IsNullOrWhiteSpace(request.NumeroLote))
        {
            query = query.Where(c => c.Lote!.NumeroLoteMfr.Contains(request.NumeroLote));
        }
        if (request.EsDevolucion.HasValue)
        {
            query = query.Where(c => c.DetalleDevId != null == request.EsDevolucion.Value);
        }

        query = query.WhereDateRange(c => c.FechaIngresoCuarentena, request.FechaInicio, request.FechaFin);

        // The entity is paged and mapped in memory so the count and the rows always match
        var pagina = await PaginatedList<DigemidInventarioCuarentena>.CreateAsync(
            query.Include(c => c.Sucursal)
                .Include(c => c.Lote).ThenInclude(l => l!.Producto)
                .OrderByDescending(c => c.FechaIngresoCuarentena),
            request.PageNumber,
            request.PageSize);

        var items = pagina.Items.Select(c => new CuarentenaResumenDto(
            c.Id, c.SucursalId, c.Sucursal?.Nombre ?? string.Empty, c.LoteId, c.Lote?.NumeroLoteMfr ?? string.Empty,
            c.Lote?.Producto?.NombreComercial ?? string.Empty, c.Lote?.FechaCaducidad, c.CantidadAislada, c.MotivoAislamiento,
            c.EstadoResolucion, c.FechaIngresoCuarentena, c.DetalleDevId is not null)).ToList();

        return Result.Success(new PaginatedList<CuarentenaResumenDto>(items, pagina.TotalCount, request.PageNumber, request.PageSize));
    }
}
