using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;

namespace SOFIA.Application.Sunat.Commands.GuardarConfiguracionSunat;

// A null secret keeps the stored one; the API key is only required the first time
public record GuardarConfiguracionSunatCommand(Guid EmpresaId, string? ApiKey, string? WebhookSecret, bool Habilitado, DateTime DesdeUtc) : ICommand, IAuditableCommand
{
    public AuditEntry? GetAuditEntry(object? resultValue) =>
        new(AuditEventos.SunatConfigGuardar, AuditTablas.SunatConfiguraciones, EmpresaId);
}
