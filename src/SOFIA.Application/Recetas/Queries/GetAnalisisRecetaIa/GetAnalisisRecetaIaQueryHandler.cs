using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Recetas.Queries.GetAnalisisRecetaIa;

public class GetAnalisisRecetaIaQueryHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IRequestHandler<GetAnalisisRecetaIaQuery, Result<AnalisisRecetaIaDto>>
{
    public async Task<Result<AnalisisRecetaIaDto>> Handle(GetAnalisisRecetaIaQuery request, CancellationToken cancellationToken)
    {
        var activo = Guid.TryParse(currentUser.EmpresaId, out var empresaId)
            && await context.Empresas.AnyAsync(e => e.Id == empresaId && e.AnalisisRecetaIaActivadoEn != null, cancellationToken);

        return Result.Success(new AnalisisRecetaIaDto(activo, currentUser.IsInRole(Rol.AdminRoleName)));
    }
}
