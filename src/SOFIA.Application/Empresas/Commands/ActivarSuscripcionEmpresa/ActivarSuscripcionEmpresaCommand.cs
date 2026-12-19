using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Empresas.Commands.ActivarSuscripcionEmpresa;

public record ActivarSuscripcionEmpresaCommand : ICommand, IAuditableCommand
{
    public Guid Id { get; init; }
    public DateTimeOffset FechaVencimiento { get; init; }

    // Null keeps the current plan; limits are only needed for extras and corporativo
    public PlanSuscripcion? Plan { get; init; }
    public int? LimiteSucursales { get; init; }
    public int? LimiteUsuarios { get; init; }
    public int? LimiteLecturasIa { get; init; }

    public AuditEntry? GetAuditEntry(object? resultValue) =>
        new(AuditEventos.EmpresaActivar, AuditTablas.Empresas, Id, $"Vence: {FechaVencimiento.UtcDateTime:yyyy-MM-dd}" + (Plan is null ? string.Empty : $", plan: {Plan}"));
}
