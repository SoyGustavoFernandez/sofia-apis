using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Domain.Common;

namespace SOFIA.Application.Transferencias.Commands.DespacharTransferencia;

public record LoteDespachoDto(Guid LoteId, decimal Cantidad);

public record DespacharTransferenciaCommand(Guid Id, List<LoteDespachoDto>? Lotes = null) : ICommand, Common.Behaviors.IProtegeReservaStock, IAuditableCommand
{
    public Common.Models.AuditEntry GetAuditEntry(object? resultValue) =>
        new("Transferencia.Despachar", "Transferencias_Cab", Id);
}
