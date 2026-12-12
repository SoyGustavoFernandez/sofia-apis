using MediatR;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Domain.Common;

namespace SOFIA.Application.DIGEMID.Commands.GenerarActaDestruccion;

public record GenerarActaDestruccionCommand(string NumeroResolucionInterna, string EmpresaResiduosBiocontaminados, string? ManifiestoTransporteDoc, DateTime FechaEjecucion, Guid RegenteResponsableId, string? RutaActaFirmadaPdf) : ICommand<Guid>, IAuditableCommand
{
    public AuditEntry? GetAuditEntry(object? resultValue) =>
        resultValue is Guid id ? new(AuditEventos.ActaDestruccion, AuditTablas.ActasDestruccion, id) : null;
}
