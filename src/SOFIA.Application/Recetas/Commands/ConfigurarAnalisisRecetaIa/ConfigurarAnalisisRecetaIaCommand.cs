using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;

namespace SOFIA.Application.Recetas.Commands.ConfigurarAnalisisRecetaIa;

public record ConfigurarAnalisisRecetaIaCommand(bool Activar, bool AceptaEnvioAGoogle) : ICommand<Guid>, IAuditableCommand
{
    // Bump it when the wording of the accepted notice changes, so the audit log shows which text was accepted
    public const string VersionAviso = "aviso-v1";

    public AuditEntry? GetAuditEntry(object? resultValue) =>
        resultValue is Guid empresaId
            ? new(Activar ? AuditEventos.RecetaIaActivar : AuditEventos.RecetaIaDesactivar, AuditTablas.Empresas, empresaId, Activar ? VersionAviso : null)
            : null;
}
