using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Legal.Queries.GetEstadoTerminos;

public class GetEstadoTerminosQueryHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IRequestHandler<GetEstadoTerminosQuery, Result<EstadoTerminosDto>>
{
    public async Task<Result<EstadoTerminosDto>> Handle(GetEstadoTerminosQuery request, CancellationToken cancellationToken)
    {
        // Only the company administrator is asked; the platform operator is the other party of the agreement
        var pendiente = currentUser.IsInRole(Rol.AdminRoleName)
            && !currentUser.EsAdminPlataforma
            && !await context.AceptacionesTerminos.AnyAsync(a => a.Version == TerminosVigentes.Version, cancellationToken);

        return Result.Success(new EstadoTerminosDto(TerminosVigentes.Version, pendiente));
    }
}
