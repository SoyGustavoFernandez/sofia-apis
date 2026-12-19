using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Domain.Common;

namespace SOFIA.Application.Legal.Queries.GetDatosTitular;

public class GetDatosTitularQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetDatosTitularQuery, Result<DatosTitularDto>>
{
    public async Task<Result<DatosTitularDto>> Handle(GetDatosTitularQuery request, CancellationToken cancellationToken)
    {
        // Read by visitors before they have an account, so there is no tenant to filter by
        var datos = await context.PlataformaDatosTitulares
            .IgnoreQueryFilters([QueryFilters.Tenant])
            .AsNoTracking()
            .OrderBy(d => d.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

        return Result.Success(datos is null
            ? new DatosTitularDto(null, null, null, null, null)
            : new DatosTitularDto(datos.RazonSocial, datos.Ruc, datos.Domicilio, datos.Correo, datos.Telefono));
    }
}
