using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Application.Sunat.Common;

namespace SOFIA.Application.Sunat.Commands.ReemitirComprobanteSunat;

// Without Cliente the new document keeps the customer of the rejected one
public record ReemitirComprobanteSunatCommand(Guid ComprobanteId, ClienteCorregidoDto? Cliente = null) : ICommand<ComprobanteReemitidoDto>, IAuditableCommand
{
    public AuditEntry? GetAuditEntry(object? resultValue) =>
        resultValue is ComprobanteReemitidoDto nuevo
            ? new(AuditEventos.SunatComprobanteReemitir, AuditTablas.SunatComprobantes, nuevo.ComprobanteId, $"reemplaza: {ComprobanteId}; numero: {nuevo.NumeroCompleto}")
            : null;
}
