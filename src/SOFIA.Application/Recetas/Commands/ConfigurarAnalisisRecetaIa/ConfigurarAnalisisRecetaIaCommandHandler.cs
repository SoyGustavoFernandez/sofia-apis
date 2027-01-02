using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Recetas.Commands.ConfigurarAnalisisRecetaIa;

public class ConfigurarAnalisisRecetaIaCommandHandler(IApplicationDbContext context, ICurrentUser currentUser, ILecturaRecetasSettings lecturaRecetas)
    : IRequestHandler<ConfigurarAnalisisRecetaIaCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(ConfigurarAnalisisRecetaIaCommand request, CancellationToken cancellationToken)
    {
        // Only a company admin may accept that patient data leaves the system; a module permission is not enough
        if (!currentUser.IsInRole(Rol.AdminRoleName))
        {
            return Result.Failure<Guid>(Error.Forbidden("Receta.AnalisisIa.SoloAdmin", "Only a company administrator can change this setting."), 403);
        }

        // Turning it off stays possible while the platform has it unavailable
        if (request.Activar && !lecturaRecetas.Habilitada)
        {
            return Result.Failure<Guid>(ILecturaRecetasSettings.NoDisponible, 409);
        }

        if (!Guid.TryParse(currentUser.EmpresaId, out var empresaId)
            || await context.Empresas.FirstOrDefaultAsync(e => e.Id == empresaId, cancellationToken) is not { } empresa)
        {
            return Result.Failure<Guid>(Error.NotFound("Empresa.NotFound", "The company does not exist."), 404);
        }

        if (request.Activar)
        {
            empresa.ActivarAnalisisRecetaIa(currentUser.Name ?? currentUser.CuentaId ?? "admin");
        }
        else
        {
            empresa.DesactivarAnalisisRecetaIa();
        }

        _ = await context.SaveChangesAsync(cancellationToken);
        return Result.Success(empresa.Id);
    }
}
