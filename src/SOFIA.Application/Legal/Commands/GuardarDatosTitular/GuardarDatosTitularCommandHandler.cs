using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Application.Security;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Legal.Commands.GuardarDatosTitular;

public class GuardarDatosTitularCommandHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IRequestHandler<GuardarDatosTitularCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(GuardarDatosTitularCommand request, CancellationToken cancellationToken)
    {
        // Checked here too because this row is shown to every company
        if (!currentUser.EsAdminPlataforma)
        {
            return Result.Failure<Guid>(PlataformaAdminPolicy.RequiredError, 403);
        }

        var datos = await context.PlataformaDatosTitulares
            .IgnoreQueryFilters([QueryFilters.Tenant])
            .OrderBy(d => d.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (datos is null)
        {
            var creados = PlataformaDatosTitular.Create(request.RazonSocial, request.Ruc, request.Domicilio, request.Correo, request.Telefono);
            if (creados.IsFailure)
            {
                return Result.Failure<Guid>(creados.Error);
            }

            datos = creados.Value;
            _ = context.PlataformaDatosTitulares.Add(datos);
        }
        else
        {
            var actualizados = datos.Update(request.RazonSocial, request.Ruc, request.Domicilio, request.Correo, request.Telefono);
            if (actualizados.IsFailure)
            {
                return Result.Failure<Guid>(actualizados.Error);
            }
        }

        _ = await context.SaveChangesAsync(cancellationToken);
        return Result.Success(datos.Id);
    }
}
