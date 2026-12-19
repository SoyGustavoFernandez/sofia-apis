using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;

namespace SOFIA.Application.Legal.Commands.GuardarDatosTitular;

public record GuardarDatosTitularCommand : ICommand<Guid>, IAuditableCommand
{
    public string RazonSocial { get; init; } = string.Empty;
    public string? Ruc { get; init; }
    public string Domicilio { get; init; } = string.Empty;
    public string Correo { get; init; } = string.Empty;
    public string Telefono { get; init; } = string.Empty;

    public AuditEntry? GetAuditEntry(object? resultValue) =>
        resultValue is Guid id
            ? new(AuditEventos.DatosTitularGuardar, AuditTablas.PlataformaDatosTitular, id, "Datos del titular guardados")
            : null;
}
