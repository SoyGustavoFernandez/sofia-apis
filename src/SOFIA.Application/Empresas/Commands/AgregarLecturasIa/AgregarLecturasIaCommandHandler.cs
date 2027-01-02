using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Application.Security;
using SOFIA.Domain.Common;

namespace SOFIA.Application.Empresas.Commands.AgregarLecturasIa;

public class AgregarLecturasIaCommandHandler(IApplicationDbContext context, ICurrentUser currentUser, ILecturaRecetasSettings lecturaRecetas)
    : IRequestHandler<AgregarLecturasIaCommand, Result>
{
    public async Task<Result> Handle(AgregarLecturasIaCommand request, CancellationToken cancellationToken)
    {
        // Checked here too because this handler reaches outside the caller's tenant
        if (!currentUser.EsAdminPlataforma)
        {
            return Result.Failure(PlataformaAdminPolicy.RequiredError, 403);
        }

        // Nobody is charged for readings that cannot be used
        if (!lecturaRecetas.Habilitada)
        {
            return Result.Failure(ILecturaRecetasSettings.NoDisponible, 409);
        }

        // Serialized per company so two operators adding packs do not overwrite each other
        await context.BloquearEmpresaAsync(request.Id, cancellationToken);
        var empresa = await context.Empresas
            .IgnoreQueryFilters([QueryFilters.Tenant])
            .FirstOrDefaultAsync(e => e.Id == request.Id, cancellationToken);

        if (empresa is null)
        {
            return Result.Failure(Error.NotFound("Empresa.NotFound", "The company does not exist."), 404);
        }

        empresa.AgregarPaquetesLecturas(request.Paquetes, DateTimeOffset.UtcNow);
        _ = await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
