using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Extensions;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Compras.Common;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Compras.Commands;

public record GuardarStockMinimoCommand(Guid SucursalId, Guid ProductoId, decimal Minimo) : ICommand;

public record GenerarPedidosCommand(Guid SucursalId, List<Guid> ProductoIds) : ICommand<List<Guid>>;

public class GuardarStockMinimoValidator : AbstractValidator<GuardarStockMinimoCommand>
{
    public GuardarStockMinimoValidator()
    {
        _ = RuleFor(v => v.SucursalId).NotEmpty();
        _ = RuleFor(v => v.ProductoId).NotEmpty();
        _ = RuleFor(v => v.Minimo).InclusiveBetween(0, StockMinimo.Maximo).PrecisionScale(12, 4, true);
    }
}

public class GenerarPedidosValidator : AbstractValidator<GenerarPedidosCommand>
{
    public GenerarPedidosValidator()
    {
        _ = RuleFor(v => v.SucursalId).NotEmpty();
        _ = RuleFor(v => v.ProductoIds).NotEmpty().Must(l => l.Count <= 200);
    }
}

public class GuardarStockMinimoHandler(IApplicationDbContext context, ISucursalAccess sucursalAccess)
    : IRequestHandler<GuardarStockMinimoCommand, Result>
{
    public async Task<Result> Handle(GuardarStockMinimoCommand request, CancellationToken cancellationToken)
    {
        if (!await sucursalAccess.CanAccessAsync(request.SucursalId, cancellationToken))
        {
            return Result.Failure(CompraAccess.SucursalNoPermitida, 403);
        }

        if (!await context.Sucursales.AnyAsync(s => s.Id == request.SucursalId, cancellationToken)
            || !await context.Medicamentos.AnyAsync(m => m.Id == request.ProductoId, cancellationToken))
        {
            return Result.Failure(Error.NotFound("Medicamento.NotFound", "The branch or product does not exist."), 404);
        }

        var existente = await context.StocksMinimos.AsTracking()
            .FirstOrDefaultAsync(s => s.SucursalId == request.SucursalId && s.ProductoId == request.ProductoId, cancellationToken);
        if (existente is null)
        {
            var nuevo = StockMinimo.Create(request.SucursalId, request.ProductoId, request.Minimo);
            if (nuevo.IsFailure)
            {
                return Result.Failure(nuevo.Error);
            }

            _ = context.StocksMinimos.Add(nuevo.Value!);
        }
        else
        {
            var result = existente.Cambiar(request.Minimo);
            if (result.IsFailure)
            {
                return result;
            }
        }

        _ = await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

public class GenerarPedidosHandler(IApplicationDbContext context, ISucursalAccess sucursalAccess, ICurrentUser currentUser)
    : IRequestHandler<GenerarPedidosCommand, Result<List<Guid>>>
{
    public async Task<Result<List<Guid>>> Handle(GenerarPedidosCommand request, CancellationToken cancellationToken)
    {
        var empleado = currentUser.GetEmpleadoId();
        var empresa = currentUser.GetEmpresaId();
        if (empleado.IsFailure || empresa.IsFailure)
        {
            return Result.Failure<List<Guid>>(empleado.IsFailure ? empleado.Error : empresa.Error, 403);
        }

        if (!await sucursalAccess.CanAccessAsync(request.SucursalId, cancellationToken))
        {
            return Result.Failure<List<Guid>>(CompraAccess.SucursalNoPermitida, 403);
        }

        // Locked before reading what is pending, so a double click cannot order the same shortage twice
        var numero = await OrdenCompraNumeracion.SiguienteAsync(context, empresa.Value, cancellationToken);
        var porReponer = (await Reposicion.CalcularAsync(context, request.SucursalId, cancellationToken))
            .Where(p => request.ProductoIds.Contains(p.ProductoId) && p.ProveedorId.HasValue)
            .ToList();
        if (porReponer.Count == 0)
        {
            return Result.Failure<List<Guid>>(Error.Conflict("Reposicion.SinProductos", "None of the products needs an order or has a supplier."), 409);
        }

        var ordenes = new List<Guid>();
        foreach (var grupo in porReponer.GroupBy(p => p.ProveedorId!.Value))
        {
            var inputs = grupo.Select(p => new LineaOrdenInput(p.ProductoId, p.PresentacionId, p.CantidadSugerida / p.FactorUnidadBase)).ToList();
            var lineas = await OrdenCompraLineas.ResolverAsync(context, request.SucursalId, grupo.Key, inputs, cancellationToken);
            if (lineas.IsFailure)
            {
                return Result.Failure<List<Guid>>(lineas.Error, lineas.StatusCode);
            }

            var orden = OrdenCompra.Create(numero++, request.SucursalId, grupo.Key, empleado.Value, null, null, lineas.Value!);
            if (orden.IsFailure)
            {
                return Result.Failure<List<Guid>>(orden.Error);
            }

            _ = context.OrdenesCompra.Add(orden.Value!);
            ordenes.Add(orden.Value!.Id);
        }

        _ = await context.SaveChangesAsync(cancellationToken);
        return Result.Success(ordenes, 201);
    }
}
