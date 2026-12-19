using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Legal.Commands.AceptarTerminos;

public class AceptarTerminosCommandHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IRequestHandler<AceptarTerminosCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(AceptarTerminosCommand request, CancellationToken cancellationToken)
    {
        // Binding the company takes its administrator, not just any user
        if (!currentUser.IsInRole(Rol.AdminRoleName))
        {
            return Result.Failure<Guid>(Error.Forbidden("Terminos.SoloAdmin", "Only a company administrator can accept the terms."), 403);
        }

        if (!Guid.TryParse(currentUser.EmpresaId, out var empresaId) || !Guid.TryParse(currentUser.CuentaId, out var cuentaId))
        {
            return Result.Failure<Guid>(Error.NotFound("Empresa.NotFound", "The company does not exist."), 404);
        }

        // Accepting twice keeps the first acceptance on record
        var previa = await context.AceptacionesTerminos.FirstOrDefaultAsync(a => a.Version == request.Version, cancellationToken);
        if (previa is not null)
        {
            return Result.Success(previa.Id);
        }

        var aceptacion = AceptacionTerminos.Create(empresaId, cuentaId, currentUser.Name ?? "admin", request.Version, currentUser.ClientIpAddress);
        _ = context.AceptacionesTerminos.Add(aceptacion);
        _ = await context.SaveChangesAsync(cancellationToken);
        return Result.Success(aceptacion.Id);
    }
}
