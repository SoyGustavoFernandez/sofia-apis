using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;

namespace SOFIA.Application.DIGEMID.Commands.ResolverCuarentena;

public record ResolverCuarentenaCommand(IReadOnlyList<Guid> RegistroIds, string Resolucion, ActaDestruccionDatos? Acta) : ICommand<Guid>, IAuditableCommand
{
    public AuditEntry? GetAuditEntry(object? resultValue) =>
        resultValue is Guid id ? new(AuditEventos.CuarentenaResolver, AuditTablas.Cuarentena, id, $"{Resolucion}: {RegistroIds.Count}") : null;
}
