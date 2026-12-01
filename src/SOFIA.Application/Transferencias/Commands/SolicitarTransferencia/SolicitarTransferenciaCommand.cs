using SOFIA.Application.Common.Behaviors;
using SOFIA.Application.Common.Interfaces;

namespace SOFIA.Application.Transferencias.Commands.SolicitarTransferencia;

public sealed record SolicitarTransferenciaCommand(Guid ContraparteId, bool EsPedido, List<CantidadPresentacionDto> Lineas) : ICommand<Guid>, IAuditableCommand
{
    public Common.Models.AuditEntry GetAuditEntry(object? resultValue) =>
        new("Transferencia.Solicitar", "Transferencias_Cab", resultValue is Guid id ? id : Guid.Empty);
}
