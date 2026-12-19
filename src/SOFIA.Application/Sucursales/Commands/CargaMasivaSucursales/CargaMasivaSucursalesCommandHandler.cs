using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Extensions;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Empresas.Common;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Sucursales.Commands.CargaMasivaSucursales;

public class CargaMasivaSucursalesCommandHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IRequestHandler<CargaMasivaSucursalesCommand, Result<int>>
{
    public async Task<Result<int>> Handle(CargaMasivaSucursalesCommand request, CancellationToken cancellationToken)
    {
        var empresaResult = currentUser.GetEmpresaId();
        if (empresaResult.IsFailure)
        {
            return Result.Failure<int>(empresaResult.Error);
        }

        // Keys already taken in the database or by an earlier row of the file are skipped like any other invalid row
        var tomados = new HashSet<string>(
            await context.Sucursales.Where(x => !x.IsDeleted).Select(x => x.Numero_Licencia).ToListAsync(cancellationToken),
            StringComparer.OrdinalIgnoreCase);

        var nuevas = new List<Sucursal>();
        foreach (var row in request.Rows)
        {
            var result = Sucursal.Create(row.Nombre, row.DireccionFisica, row.NumeroLicencia, null, empresaResult.Value);
            if (result.IsSuccess && tomados.Add(result.Value.Numero_Licencia))
            {
                nuevas.Add(result.Value);
            }
        }

        // The whole file is rejected when it does not fit in the plan, so nothing is half imported
        if (nuevas.Count > 0)
        {
            var cupo = await context.ValidarCupoSucursalesAsync(empresaResult.Value, nuevas.Count, cancellationToken);
            if (cupo.IsFailure)
            {
                return Result.Failure<int>(cupo.Error);
            }
        }

        foreach (var sucursal in nuevas)
        {
            _ = context.Sucursales.Add(sucursal);
        }

        _ = await context.SaveChangesAsync(cancellationToken);
        return Result.Success<int>(nuevas.Count);
    }
}
