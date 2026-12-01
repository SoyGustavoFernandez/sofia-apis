using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;

namespace SOFIA.Application.Transferencias.Commands.CancelarTransferencia;

public record CancelarTransferenciaCommand(Guid Id, string Motivo, bool CerrarDiferencia = false) : ICommand, IAuditableCommand
{
    public Common.Models.AuditEntry GetAuditEntry(object? resultValue) =>
        new(CerrarDiferencia ? "Transferencia.CerrarDiferencia" : "Transferencia.Cancelar", "Transferencias_Cab", Id);
}
