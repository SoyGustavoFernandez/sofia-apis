using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;

namespace SOFIA.Application.Empresas.Commands.AgregarLecturasIa;

// Adds packs of extra readings that expire with the current reading period
public record AgregarLecturasIaCommand : ICommand, IAuditableCommand
{
    public Guid Id { get; init; }
    public int Paquetes { get; init; }

    public AuditEntry? GetAuditEntry(object? resultValue) =>
        new(AuditEventos.EmpresaPaqueteIa, AuditTablas.Empresas, Id, $"Paquetes: {Paquetes}");
}
