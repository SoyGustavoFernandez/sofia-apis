using MediatR;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Proveedores.Common;
using SOFIA.Domain.Common;

namespace SOFIA.Application.Proveedores.Commands.CreateProveedor;

public class CreateProveedorCommandHandler(IApplicationDbContext dbContext) : IRequestHandler<CreateProveedorCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(CreateProveedorCommand request, CancellationToken cancellationToken)
    {
        var createResult = Domain.Entities.ProveedorDistribuidor.Create(request.RazonSocial, request.TaxId, request.TerminosFinancieros, request.CalificacionEsg);
        if (createResult.IsFailure)
        {
            return Result.Failure<Guid>(createResult.Error);
        }

        var entity = createResult.Value!;
        var credito = entity.EstablecerDiasCredito(request.DiasCredito);
        if (credito.IsFailure)
        {
            return Result.Failure<Guid>(credito.Error);
        }

        var duplicado = await ProveedorDuplicateChecker.FindAsync(dbContext, null, request.RazonSocial, request.TaxId, cancellationToken);
        if (duplicado is not null)
        {
            return Result.Failure<Guid>(duplicado, 409);
        }

        _ = dbContext.Proveedores.Add(entity);
        _ = await dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success(entity.Id);

    }
}
