using MediatR;
using SOFIA.Application.Common.Models;
using SOFIA.Domain.Common;

namespace SOFIA.Application.Auditoria.Queries.GetAuditoria;

public record GetAuditoriaQuery : IRequest<Result<PaginatedList<AuditoriaEventoDto>>>
{
    public DateTime? FechaInicio { get; init; }
    public DateTime? FechaFin { get; init; }
    public Guid? EmpleadoId { get; init; }
    public string? TipoAccion { get; init; }
    public int PageNumber { get; init; } = 1;
    public int PageSize { get; init; } = 10;
}

public record AuditoriaEventoDto(
    Guid Id,
    DateTime FechaHoraEvento,
    Guid EmpleadoId,
    string EmpleadoNombre,
    string TipoAccion,
    string TablaAfectada,
    Guid RegistroIdAfectado,
    string? DireccionIp);
