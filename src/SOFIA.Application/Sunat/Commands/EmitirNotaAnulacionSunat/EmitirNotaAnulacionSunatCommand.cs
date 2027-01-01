using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Application.Sunat.Common;

namespace SOFIA.Application.Sunat.Commands.EmitirNotaAnulacionSunat;

public record EmitirNotaAnulacionSunatCommand(Guid ComprobanteId) : ICommand<ComprobanteReemitidoDto>, IAuditableCommand
{
    public AuditEntry? GetAuditEntry(object? resultValue) =>
        resultValue is ComprobanteReemitidoDto nota
            ? new(AuditEventos.SunatNotaAnulacion, AuditTablas.SunatComprobantes, nota.ComprobanteId, $"anula: {ComprobanteId}; numero: {nota.NumeroCompleto}")
            : null;
}
