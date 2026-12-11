using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Domain.Common;

namespace SOFIA.Application.Empleados.Commands.DeleteEmpleado;

public class DeleteEmpleadoCommandHandler(IApplicationDbContext context) : IRequestHandler<DeleteEmpleadoCommand, Result>
{
    public async Task<Result> Handle(DeleteEmpleadoCommand request, CancellationToken cancellationToken)
    {
        var entity = await context.Empleados
            .Include(e => e.Sucursal_Gerenciada)
            .FirstOrDefaultAsync(e => e.Id == request.Id, cancellationToken);

        if (entity == null)
        {
            return Result.Failure(Error.NotFound("Empleado.NotFound", $"Empleado with ID {request.Id} was not found."), 404);
        }

        if (entity.Sucursal_Gerenciada != null)
        {
            return Result.Failure(
                Error.Conflict("Empleado.EsGerente", "Cannot delete an employee who manages a branch."),
                409);
        }

        // The account must be deleted first: removing only the employee would leave a hidden account that keeps the username taken
        var tieneCuenta = await context.Cuentas
            .AnyAsync(c => c.EmpleadoId == request.Id && !c.IsDeleted, cancellationToken);
        if (tieneCuenta)
        {
            return Result.Failure(
                Error.Conflict("Empleado.ConCuenta", "Cannot delete an employee who has a user account."),
                409);
        }

        _ = context.Empleados.Remove(entity);

        _ = await context.SaveChangesAsync(cancellationToken);

        return Result.Success(204);
    }
}
