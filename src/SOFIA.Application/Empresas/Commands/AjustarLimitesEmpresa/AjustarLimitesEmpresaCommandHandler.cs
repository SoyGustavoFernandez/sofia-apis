using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Application.Security;
using SOFIA.Domain.Common;

namespace SOFIA.Application.Empresas.Commands.AjustarLimitesEmpresa;

public class AjustarLimitesEmpresaCommandHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IRequestHandler<AjustarLimitesEmpresaCommand, Result>
{
    public async Task<Result> Handle(AjustarLimitesEmpresaCommand request, CancellationToken cancellationToken)
    {
        // Checked here too because this handler reaches outside the caller's tenant
        if (!currentUser.EsAdminPlataforma)
        {
            return Result.Failure(PlataformaAdminPolicy.RequiredError, 403);
        }

        var empresa = await context.Empresas
            .IgnoreQueryFilters([QueryFilters.Tenant])
            .FirstOrDefaultAsync(e => e.Id == request.Id, cancellationToken);

        if (empresa is null)
        {
            return Result.Failure(Error.NotFound("Empresa.NotFound", "The company does not exist."), 404);
        }

        var result = empresa.DefinirLimites(request.LimiteSucursales, request.LimiteUsuarios, request.LimiteLecturasIa);
        if (result.IsFailure)
        {
            return result;
        }

        _ = await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
