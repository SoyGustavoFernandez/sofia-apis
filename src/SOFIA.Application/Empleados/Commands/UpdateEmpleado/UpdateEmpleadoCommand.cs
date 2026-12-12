using FluentValidation;
using MediatR;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Domain.Common;

namespace SOFIA.Application.Empleados.Commands.UpdateEmpleado;

public record UpdateEmpleadoCommand : ICommand, IAuditableCommand
{
    public AuditEntry? GetAuditEntry(object? resultValue) => new(AuditEventos.EmpleadoActualizar, AuditTablas.Empleados, Id);

    public Guid Id { get; init; }
    public Guid Sucursal_Base_ID { get; init; }
    public string Nombres { get; init; } = string.Empty;
    public string Apellido_Paterno { get; init; } = string.Empty;
    public string? Apellido_Materno { get; init; }
    public string? Licencia_Prof { get; init; }
    public string? Email { get; init; }
    public byte[]? Huella_Biometrica { get; init; }
}
