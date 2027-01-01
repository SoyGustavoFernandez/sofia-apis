using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Behaviors;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Compras.Common;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Compras.Commands;

public record EnviarOrdenCompraCommand(Guid Id) : ICommand;

public record AnularOrdenCompraCommand(Guid Id) : ICommand;

// Serializable so the score is calculated over a stable set of closed orders
public record CerrarOrdenCompraCommand(Guid Id) : ICommand, IProtegeReservaStock;

public class EnviarOrdenCompraHandler(IApplicationDbContext context, ISucursalAccess sucursalAccess)
    : IRequestHandler<EnviarOrdenCompraCommand, Result>
{
    public async Task<Result> Handle(EnviarOrdenCompraCommand request, CancellationToken cancellationToken)
    {
        var orden = await CompraAccess.CargarAsync(context.OrdenesCompra.AsTracking(), sucursalAccess, request.Id, cancellationToken);
        if (orden.IsFailure)
        {
            return Result.Failure(orden.Error, orden.StatusCode);
        }

        var result = orden.Value!.Enviar(DateTimeOffset.UtcNow);
        if (result.IsFailure)
        {
            return result;
        }

        _ = await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

public class AnularOrdenCompraHandler(IApplicationDbContext context, ISucursalAccess sucursalAccess)
    : IRequestHandler<AnularOrdenCompraCommand, Result>
{
    public async Task<Result> Handle(AnularOrdenCompraCommand request, CancellationToken cancellationToken)
    {
        var orden = await CompraAccess.CargarAsync(context.OrdenesCompra.AsTracking(), sucursalAccess, request.Id, cancellationToken);
        if (orden.IsFailure)
        {
            return Result.Failure(orden.Error, orden.StatusCode);
        }

        var result = orden.Value!.Anular(DateTimeOffset.UtcNow);
        if (result.IsFailure)
        {
            return result;
        }

        _ = await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

public class CerrarOrdenCompraHandler(IApplicationDbContext context, ISucursalAccess sucursalAccess)
    : IRequestHandler<CerrarOrdenCompraCommand, Result>
{
    public async Task<Result> Handle(CerrarOrdenCompraCommand request, CancellationToken cancellationToken)
    {
        var orden = await CompraAccess.CargarAsync(context.OrdenesCompra.AsTracking(), sucursalAccess, request.Id, cancellationToken);
        if (orden.IsFailure)
        {
            return Result.Failure(orden.Error, orden.StatusCode);
        }

        var result = orden.Value!.CerrarConFaltantes(DateTimeOffset.UtcNow);
        if (result.IsFailure)
        {
            return result;
        }

        _ = await context.SaveChangesAsync(cancellationToken);
        await CumplimientoProveedor.RecalcularAsync(context, orden.Value.ProveedorId, cancellationToken);
        return Result.Success();
    }
}
