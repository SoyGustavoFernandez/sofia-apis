using SOFIA.Application.Common.Behaviors;
using SOFIA.Application.Common.Interfaces;

namespace SOFIA.Application.Transferencias.Commands.AceptarTransferencia;

public sealed record AceptarTransferenciaCommand(Guid Id, List<CantidadPresentacionDto> Lineas) : ICommand, IProtegeReservaStock, IAuditableCommand
{
    public Common.Models.AuditEntry GetAuditEntry(object? resultValue) =>
        new("Transferencia.Aceptar", "Transferencias_Cab", Id);
}
