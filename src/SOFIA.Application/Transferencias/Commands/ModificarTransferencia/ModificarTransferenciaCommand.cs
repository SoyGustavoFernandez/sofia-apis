using SOFIA.Application.Common.Behaviors;
using SOFIA.Application.Common.Interfaces;

namespace SOFIA.Application.Transferencias.Commands.ModificarTransferencia;

public sealed record ModificarTransferenciaCommand(Guid Id, List<CantidadPresentacionDto> Lineas) : ICommand, IProtegeReservaStock, IAuditableCommand
{
    public Common.Models.AuditEntry GetAuditEntry(object? resultValue) =>
        new("Transferencia.Modificar", "Transferencias_Cab", Id);
}
