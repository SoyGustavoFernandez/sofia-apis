using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Application.Empresas.Common;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Security.Commands.Register;

public class RegisterAccountCommandHandler(
    IApplicationDbContext context,
    IPasswordHasher passwordHasher,
    ICurrentUser currentUser) : IRequestHandler<RegisterAccountCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(RegisterAccountCommand request, CancellationToken cancellationToken)
    {
        // These 3 checks must be sequential â€” EF Core does not support concurrent queries on the same DbContext
        var empleadoExists = await context.Empleados
            .AnyAsync(e => e.Id == request.EmpleadoId && !e.IsDeleted, cancellationToken);
        var cuentaExists = await context.Cuentas
            .AnyAsync(c => c.EmpleadoId == request.EmpleadoId && !c.IsDeleted, cancellationToken);
        // Usernames are unique across tenants because login does not ask for the company
        var usernameTaken = await context.Cuentas
            .IgnoreQueryFilters([QueryFilters.Tenant])
            .AnyAsync(c => c.NombreUsuario == request.NombreUsuario && !c.IsDeleted, cancellationToken);

        if (!empleadoExists)
        {
            return Result.Failure<Guid>(Error.NotFound("Empleado.NotFound", "The specified employee does not exist."), 404);
        }

        if (cuentaExists)
        {
            return Result.Failure<Guid>(Error.Conflict("Auth.DuplicateAccount", "This employee already has a linked user account."), 409);
        }

        if (usernameTaken)
        {
            return Result.Failure<Guid>(Error.Conflict("Auth.DuplicateUsername", "Username is already in use."), 409);
        }

        var tenantId = Guid.TryParse(currentUser.EmpresaId, out var id) ? id : (Guid?)null;
        var passwordHash = passwordHasher.Hash(request.Password);

        var result = Cuenta.Create(request.EmpleadoId, request.NombreUsuario, passwordHash, tenantId);

        if (result.IsFailure)
        {
            return Result.Failure<Guid>(result.Error);
        }

        if (tenantId is { } empresaId)
        {
            var cupo = await context.ValidarCupoUsuariosAsync(empresaId, cancellationToken);
            if (cupo.IsFailure)
            {
                return Result.Failure<Guid>(cupo.Error);
            }
        }

        _ = context.Cuentas.Add(result.Value!);
        _ = await context.SaveChangesAsync(cancellationToken);

        return Result.Success(result.Value!.Id);
    }
}
