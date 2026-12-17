using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Extensions;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Auditoria.Queries.GetAuditoria;

public class GetAuditoriaQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetAuditoriaQuery, Result<PaginatedList<AuditoriaEventoDto>>>
{
    public async Task<Result<PaginatedList<AuditoriaEventoDto>>> Handle(GetAuditoriaQuery request, CancellationToken cancellationToken)
    {
        // The tenant filter already limits the trail to the caller's company
        var query = context.AuditoriasEventosSeguridad
            .AsNoTracking()
            .Where(e => !e.IsDeleted);

        query = query.WhereDateRange(e => e.FechaHoraEvento, request.FechaInicio, request.FechaFin);

        if (request.EmpleadoId.HasValue)
        {
            query = query.Where(e => e.EmpleadoId == request.EmpleadoId.Value);
        }

        if (!string.IsNullOrWhiteSpace(request.TipoAccion))
        {
            var tipo = request.TipoAccion.Trim();
            query = query.Where(e => e.TipoAccion == tipo);
        }

        var page = await PaginatedList<AuditoriaEventoSeguridad>.CreateAsync(
            query.OrderByDescending(e => e.FechaHoraEvento).ThenBy(e => e.Id),
            request.PageNumber,
            request.PageSize);

        // Names are read apart from the page so the count and the rows stay consistent; deleted employees keep their name in old events
        var empleadoIds = page.Items.Select(e => e.EmpleadoId).Distinct().ToList();
        var nombres = await context.Empleados
            .IgnoreQueryFilters([QueryFilters.SoftDelete])
            .AsNoTracking()
            .Where(e => empleadoIds.Contains(e.Id))
            .Select(e => new { e.Id, e.Nombres, e.Apellido_Paterno, e.Apellido_Materno })
            .ToListAsync(cancellationToken);
        var nombrePorId = nombres.ToDictionary(
            e => e.Id,
            e => string.Join(" ", new[] { e.Nombres, e.Apellido_Paterno, e.Apellido_Materno }.Where(p => !string.IsNullOrWhiteSpace(p))));

        var items = page.Items.Select(e => new AuditoriaEventoDto(
            e.Id,
            e.FechaHoraEvento,
            e.EmpleadoId,
            nombrePorId.GetValueOrDefault(e.EmpleadoId, string.Empty),
            e.TipoAccion,
            e.TablaAfectada,
            e.RegistroIdAfectado,
            e.DireccionIp)).ToList();

        return Result.Success(new PaginatedList<AuditoriaEventoDto>(items, page.TotalCount, page.PageNumber, request.PageSize));
    }
}
