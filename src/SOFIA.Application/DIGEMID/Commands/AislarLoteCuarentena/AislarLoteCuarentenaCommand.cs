using MediatR;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Domain.Common;

namespace SOFIA.Application.DIGEMID.Commands.AislarLoteCuarentena;

public record AislarLoteCuarentenaCommand(Guid LoteId, Guid? DetalleDevId, decimal CantidadAislada, string MotivoAislamiento, string EstadoResolucion) : ICommand<Guid>, IAuditableCommand
{
    public AuditEntry? GetAuditEntry(object? resultValue) =>
        resultValue is Guid id ? new(AuditEventos.CuarentenaAislar, AuditTablas.Cuarentena, id) : null;
}
