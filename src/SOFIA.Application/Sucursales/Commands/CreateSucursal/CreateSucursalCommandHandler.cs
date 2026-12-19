using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Extensions;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Empresas.Common;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Sucursales.Commands.CreateSucursal;

public class CreateSucursalCommandHandler(IApplicationDbContext context, ICurrentUser currentUser) : IRequestHandler<CreateSucursalCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(CreateSucursalCommand request, CancellationToken cancellationToken)
    {
        var empresaResult = currentUser.GetEmpresaId();
        if (empresaResult.IsFailure)
        {
            return Result.Failure<Guid>(empresaResult.Error);
        }

        var result = Sucursal.Create(
            request.Nombre,
            request.DireccionFisica,
            request.NumeroLicencia,
            request.GerenteId,
            empresaResult.Value);

        if (!result.IsSuccess)
        {
            return Result.Failure<Guid>(result.Error);
        }

        var facturacion = result.Value.ConfigurarFacturacion(request.CodigoEstablecimiento, request.FormatoImpresion);
        if (facturacion.IsFailure)
        {
            return Result.Failure<Guid>(facturacion.Error);
        }

        var duplicado = await context.Sucursales
            .AnyAsync(s => s.Numero_Licencia == request.NumeroLicencia && !s.IsDeleted, cancellationToken);
        if (duplicado)
        {
            return Result.Failure<Guid>(Error.Conflict("Sucursal.NumeroLicencia.Duplicado", "Another branch already uses this license number."), 409);
        }

        // Tenant-filtered: the establishment code identifies the branch in SUNAT, so a company cannot repeat it
        if (request.CodigoEstablecimiento is { Length: > 0 } codigo
            && await context.Sucursales.AnyAsync(s => s.CodigoEstablecimiento == codigo && !s.IsDeleted, cancellationToken))
        {
            return Result.Failure<Guid>(Error.Conflict("Sucursal.CodigoEstablecimiento.Duplicado", "Another branch already uses this establishment code."), 409);
        }
        // Tenant-filtered lookup: an employee of another company must not be stored as manager
        if (request.GerenteId is { } gerenteId && !await context.Empleados.AnyAsync(e => e.Id == gerenteId, cancellationToken))
        {
            return Result.Failure<Guid>(Error.NotFound("Empleado.NotFound", "The specified employee does not exist."), 404);
        }

        // One manager per branch: the database also enforces it with a unique index
        if (request.GerenteId is { } managerId && await context.Sucursales.AnyAsync(s => s.Gerente_ID == managerId && !s.IsDeleted, cancellationToken))
        {
            return Result.Failure<Guid>(Error.Conflict("Sucursal.Gerente.Duplicado", "This employee already manages another branch."), 409);
        }

        var cupo = await context.ValidarCupoSucursalesAsync(empresaResult.Value, 1, cancellationToken);
        if (cupo.IsFailure)
        {
            return Result.Failure<Guid>(cupo.Error);
        }

        _ = context.Sucursales.Add(result.Value);
        _ = await context.SaveChangesAsync(cancellationToken);

        return Result.Success(result.Value.Id, 201);
    }
}
