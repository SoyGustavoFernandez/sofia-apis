using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Behaviors;
using SOFIA.Application.Common.Extensions;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Compras.Common;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;

namespace SOFIA.Application.Compras.Commands;

public record LineaDevolucionInput(Guid RecepcionDetalleId, decimal CantidadBase);

public record DevolverAProveedorCommand(Guid OrdenId, MotivoDevolucionProveedor Motivo, string? Notas, List<LineaDevolucionInput> Lineas)
    : ICommand<Guid>, IProtegeReservaStock;

public class DevolverAProveedorValidator : AbstractValidator<DevolverAProveedorCommand>
{
    public DevolverAProveedorValidator()
    {
        _ = RuleFor(v => v.OrdenId).NotEmpty();
        _ = RuleFor(v => v.Motivo).IsInEnum();
        _ = RuleFor(v => v.Notas).MaximumLength(DevolucionProveedor.NotasMaxLength);
        _ = RuleFor(v => v.Lineas).NotEmpty().Must(l => l.Count <= 200 && l.Select(x => x.RecepcionDetalleId).Distinct().Count() == l.Count);
        _ = RuleForEach(v => v.Lineas).ChildRules(l =>
            l.RuleFor(x => x.CantidadBase).GreaterThan(0).PrecisionScale(12, 4, true));
    }
}

public class DevolverAProveedorHandler(IApplicationDbContext context, ISucursalAccess sucursalAccess, ICurrentUser currentUser)
    : IRequestHandler<DevolverAProveedorCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(DevolverAProveedorCommand request, CancellationToken cancellationToken)
    {
        var empleado = currentUser.GetEmpleadoId();
        if (empleado.IsFailure)
        {
            return Result.Failure<Guid>(empleado.Error, 403);
        }

        var cargada = await CompraAccess.CargarAsync(
            context.OrdenesCompra.AsNoTracking().Include(o => o.Detalles).Include(o => o.Recepciones).ThenInclude(r => r.Detalles),
            sucursalAccess, request.OrdenId, cancellationToken);
        if (cargada.IsFailure)
        {
            return Result.Failure<Guid>(cargada.Error, cargada.StatusCode);
        }

        var orden = cargada.Value!;
        var devolvibles = await Devolvibles.CalcularAsync(context, orden, cancellationToken);
        var lineas = new List<LineaDevolucionProveedor>(request.Lineas.Count);
        var retirado = new Dictionary<Guid, decimal>();

        foreach (var input in request.Lineas)
        {
            var disponible = devolvibles.Find(d => d.RecepcionDetalleId == input.RecepcionDetalleId);
            retirado[disponible?.LoteId ?? Guid.Empty] = retirado.GetValueOrDefault(disponible?.LoteId ?? Guid.Empty) + input.CantidadBase;
            if (disponible is null || input.CantidadBase > disponible.Disponible || retirado[disponible.LoteId] > disponible.Stock)
            {
                return Result.Failure<Guid>(Error.Validation("DevolucionProveedor.Cantidad", "More units than can be returned of that lot."));
            }

            lineas.Add(new LineaDevolucionProveedor(
                disponible.RecepcionDetalleId, disponible.LoteId, disponible.ProductoNombre, disponible.NumeroLote, input.CantidadBase, disponible.CostoUnitarioBase));
        }

        var devolucion = DevolucionProveedor.Create(
            orden.Id, orden.ProveedorId, orden.SucursalId, empleado.Value, request.Motivo, request.Notas, DateTimeOffset.UtcNow, lineas);
        if (devolucion.IsFailure)
        {
            return Result.Failure<Guid>(devolucion.Error);
        }

        await RetirarStockAsync(orden.SucursalId, retirado, cancellationToken);
        await AplicarADeudaAsync(orden, devolucion.Value!, request.Lineas, cancellationToken);

        _ = context.DevolucionesProveedor.Add(devolucion.Value!);
        _ = await context.SaveChangesAsync(cancellationToken);
        return Result.Success(devolucion.Value!.Id, 201);
    }

    // Expired or retained lots can be returned, so the stock is taken directly and not through the sale rules
    private async Task RetirarStockAsync(Guid sucursalId, Dictionary<Guid, decimal> retirado, CancellationToken cancellationToken)
    {
        foreach (var (loteId, cantidad) in retirado)
        {
            var saldo = await context.LotesEnSucursal.AsTracking().FirstAsync(x => x.SucursalId == sucursalId && x.LoteId == loteId, cancellationToken);
            saldo.UpdateStock(saldo.CantidadFisica - cantidad);

            if (saldo.CantidadFisica > 0)
            {
                continue;
            }

            // Nothing is left to destroy, so its quarantine ends as returned
            var retenidos = await context.DigemidInventarioCuarentena.AsTracking()
                .Where(q => q.SucursalId == sucursalId && q.LoteId == loteId && q.EstadoResolucion == EstadoResolucionCuarentena.Retenido)
                .ToListAsync(cancellationToken);
            retenidos.ForEach(q => q.MarcarDevuelto());
        }
    }

    // The debt of the returned reception goes down first, then the other open debts of that supplier
    private async Task AplicarADeudaAsync(
        OrdenCompra orden, DevolucionProveedor devolucion, List<LineaDevolucionInput> lineas, CancellationToken cancellationToken)
    {
        var detalleIds = lineas.Select(l => l.RecepcionDetalleId).ToHashSet();
        var recepciones = orden.Recepciones.Where(r => r.Detalles.Any(d => detalleIds.Contains(d.Id))).Select(r => r.Id).ToHashSet();

        var abiertas = await context.CuentasPorPagar.AsTracking()
            .Where(c => c.ProveedorId == orden.ProveedorId && c.Monto > c.MontoPagado + c.MontoAcreditado)
            .ToListAsync(cancellationToken);

        foreach (var cuenta in abiertas.OrderByDescending(c => recepciones.Contains(c.RecepcionId)).ThenBy(c => c.FechaVencimiento))
        {
            devolucion.ConsumirSaldo(cuenta.Acreditar(devolucion.SaldoFavor));
        }
    }
}
