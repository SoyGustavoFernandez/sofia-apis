using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Domain.Common;

namespace SOFIA.Application.Auditoria.Queries.GetAuditoriaById;

public class GetAuditoriaByIdQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetAuditoriaByIdQuery, Result<AuditoriaEventoDetalleDto>>
{
    public async Task<Result<AuditoriaEventoDetalleDto>> Handle(GetAuditoriaByIdQuery request, CancellationToken cancellationToken)
    {
        var evento = await context.AuditoriasEventosSeguridad
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == request.Id && !e.IsDeleted, cancellationToken);

        if (evento is null)
        {
            return Result.Failure<AuditoriaEventoDetalleDto>(Error.NotFound("Auditoria.NotFound", "The audit event does not exist."), 404);
        }

        var empleado = await context.Empleados
            .IgnoreQueryFilters([QueryFilters.SoftDelete])
            .AsNoTracking()
            .Where(e => e.Id == evento.EmpleadoId)
            .Select(e => new { e.Nombres, e.Apellido_Paterno, e.Apellido_Materno })
            .FirstOrDefaultAsync(cancellationToken);

        var nombre = empleado is null
            ? string.Empty
            : string.Join(" ", new[] { empleado.Nombres, empleado.Apellido_Paterno, empleado.Apellido_Materno }.Where(p => !string.IsNullOrWhiteSpace(p)));

        return Result.Success(new AuditoriaEventoDetalleDto(
            evento.Id,
            evento.FechaHoraEvento,
            evento.EmpleadoId,
            nombre,
            evento.TipoAccion,
            evento.TablaAfectada,
            evento.RegistroIdAfectado,
            evento.DireccionIp,
            evento.PayloadAnterior,
            evento.PayloadNuevo));
    }
}
