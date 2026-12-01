using SOFIA.Application.Common.Behaviors;
using SOFIA.Application.Common.Interfaces;

namespace SOFIA.Application.Transferencias.Commands.SolicitarRetorno;

public sealed record SolicitarRetornoCommand(Guid Id) : ICommand<Guid>, IProtegeReservaStock, IAuditableCommand
{
    public Common.Models.AuditEntry GetAuditEntry(object? resultValue) =>
        new("Transferencia.SolicitarRetorno", "Transferencias_Cab", Id);
}
