using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;

namespace SOFIA.Application.Empresas.Commands.AjustarLimitesEmpresa;

// Replaces the company's own limits; a null value goes back to the plan's default
public record AjustarLimitesEmpresaCommand : ICommand, IAuditableCommand
{
    public Guid Id { get; init; }
    public int? LimiteSucursales { get; init; }
    public int? LimiteUsuarios { get; init; }
    public int? LimiteLecturasIa { get; init; }

    public AuditEntry? GetAuditEntry(object? resultValue) =>
        new(AuditEventos.EmpresaAjustarLimites, AuditTablas.Empresas, Id,
            $"Sucursales: {LimiteSucursales?.ToString() ?? "plan"}, usuarios: {LimiteUsuarios?.ToString() ?? "plan"}, lecturas: {LimiteLecturasIa?.ToString() ?? "plan"}");
}
