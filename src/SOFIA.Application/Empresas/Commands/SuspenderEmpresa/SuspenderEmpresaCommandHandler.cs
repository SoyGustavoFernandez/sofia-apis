using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Application.Empresas.Common;
using SOFIA.Application.Security;
using SOFIA.Domain.Common;

namespace SOFIA.Application.Empresas.Commands.SuspenderEmpresa;

public class SuspenderEmpresaCommandHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IRequestHandler<SuspenderEmpresaCommand, Result>
{
    public async Task<Result> Handle(SuspenderEmpresaCommand request, CancellationToken cancellationToken)
    {
        // Checked here too because this handler reaches outside the caller's tenant
        if (!currentUser.EsAdminPlataforma)
        {
            return Result.Failure(PlataformaAdminPolicy.RequiredError, 403);
        }

        // Blocking the operator's own company would lock out the only account able to undo it
        if (currentUser.EsSuPropiaEmpresa(request.Id))
        {
            return Result.Failure(EmpresaPlataformaExtensions.PropiaEmpresaError, 409);
        }

        var empresa = await context.Empresas
            .IgnoreQueryFilters([QueryFilters.Tenant])
            .FirstOrDefaultAsync(e => e.Id == request.Id, cancellationToken);

        if (empresa is null)
        {
            return Result.Failure(Error.NotFound("Empresa.NotFound", "The company does not exist."), 404);
        }

        empresa.Suspender();

        _ = await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
