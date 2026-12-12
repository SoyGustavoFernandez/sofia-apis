using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Domain.Common;

namespace SOFIA.Application.Empleados.Commands.DeleteEmpleado;

public record DeleteEmpleadoCommand(Guid Id) : ICommand, IAuditableCommand
{
    public AuditEntry? GetAuditEntry(object? resultValue) => new(AuditEventos.EmpleadoEliminar, AuditTablas.Empleados, Id);
}
