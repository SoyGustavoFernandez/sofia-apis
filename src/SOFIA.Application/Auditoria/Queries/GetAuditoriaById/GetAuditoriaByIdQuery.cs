using MediatR;
using SOFIA.Domain.Common;

namespace SOFIA.Application.Auditoria.Queries.GetAuditoriaById;

public record GetAuditoriaByIdQuery(Guid Id) : IRequest<Result<AuditoriaEventoDetalleDto>>;

public record AuditoriaEventoDetalleDto(
    Guid Id,
    DateTime FechaHoraEvento,
    Guid EmpleadoId,
    string EmpleadoNombre,
    string TipoAccion,
    string TablaAfectada,
    Guid RegistroIdAfectado,
    string? DireccionIp,
    string? PayloadAnterior,
    string? PayloadNuevo);
