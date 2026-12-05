using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;

namespace SOFIA.Application.Sunat.Commands.ReintentarEnvioSunat;

public record ReintentarEnvioSunatCommand(Guid ComprobanteId) : ICommand, IAuditableCommand
{
    public AuditEntry? GetAuditEntry(object? resultValue) =>
        new(AuditEventos.SunatEnvioReintentar, AuditTablas.SunatEnvios, ComprobanteId);
}
