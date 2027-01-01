using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Behaviors;
using SOFIA.Application.Common.Extensions;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Compras.Common;
using SOFIA.Application.CuentasPorPagar;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;

namespace SOFIA.Application.Compras.Commands;

// Quantity and cost are in the ordered unit; one order line may arrive split in several lots
public record LineaRecepcionInput(
    Guid DetalleId,
    decimal Cantidad,
    string NumeroLote,
    DateTimeOffset FechaCaducidad,
    decimal? CostoUnitario = null);

public record RecibirOrdenCompraCommand(Guid Id, string? Documento, List<LineaRecepcionInput> Lineas) : ICommand<Guid>, IProtegeReservaStock;

public class RecibirOrdenCompraValidator : AbstractValidator<RecibirOrdenCompraCommand>
{
    public RecibirOrdenCompraValidator()
    {
        _ = RuleFor(v => v.Id).NotEmpty();
        _ = RuleFor(v => v.Documento).MaximumLength(OrdenCompra.DocumentoMaxLength);
        _ = RuleFor(v => v.Lineas).NotEmpty().Must(l => l.Count <= 500);
        _ = RuleForEach(v => v.Lineas).ChildRules(l =>
        {
            _ = l.RuleFor(x => x.DetalleId).NotEmpty();
            _ = l.RuleFor(x => x.Cantidad).GreaterThan(0).LessThanOrEqualTo(OrdenCompra.CantidadBaseMaxima).PrecisionScale(12, 4, true);
            _ = l.RuleFor(x => x.NumeroLote).NotEmpty().MaximumLength(100)
                .Must(n => !string.Equals(n?.Trim(), LoteInventario.NumeroSinControl, StringComparison.OrdinalIgnoreCase))
                .WithErrorCode("OrdenCompra.Lote.Reservado");
            _ = l.RuleFor(x => x.FechaCaducidad).NotEmpty();
            _ = l.RuleFor(x => x.CostoUnitario).InclusiveBetween(0, 9_999_999m);
        });
    }
}

public class RecibirOrdenCompraHandler(IApplicationDbContext context, ISucursalAccess sucursalAccess, ICurrentUser currentUser)
    : IRequestHandler<RecibirOrdenCompraCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(RecibirOrdenCompraCommand request, CancellationToken cancellationToken)
    {
        var empleado = currentUser.GetEmpleadoId();
        if (empleado.IsFailure)
        {
            return Result.Failure<Guid>(empleado.Error, 403);
        }

        var cargada = await CompraAccess.CargarAsync(
            context.OrdenesCompra.AsTracking().Include(o => o.Detalles), sucursalAccess, request.Id, cancellationToken);
        if (cargada.IsFailure)
        {
            return Result.Failure<Guid>(cargada.Error, cargada.StatusCode);
        }

        var orden = cargada.Value!;
        var ahora = DateTimeOffset.UtcNow;
        var lotes = new Dictionary<(Guid, string), LoteInventario>();
        var lineas = new List<LineaRecepcion>(request.Lineas.Count);

        foreach (var input in request.Lineas)
        {
            var detalle = orden.Detalles.FirstOrDefault(d => d.Id == input.DetalleId);
            if (detalle is null)
            {
                return Result.Failure<Guid>(Error.Validation("OrdenCompra.Recepcion.Invalida", "A received line does not belong to the order."));
            }

            var lote = await ResolverLoteAsync(lotes, detalle.ProductoId, input, ahora, cancellationToken);
            if (lote.IsFailure)
            {
                return Result.Failure<Guid>(lote.Error, lote.StatusCode);
            }

            var costoBase = input.CostoUnitario.HasValue
                ? Math.Round(input.CostoUnitario.Value / detalle.FactorUnidadBase, 4, MidpointRounding.AwayFromZero)
                : detalle.CostoUnitarioBaseEsperado;

            lineas.Add(new LineaRecepcion(detalle.Id, lote.Value!.Id, input.Cantidad, costoBase));
        }

        var recepcion = orden.Recibir(empleado.Value, request.Documento, lineas, ahora);
        if (recepcion.IsFailure)
        {
            return Result.Failure<Guid>(recepcion.Error, recepcion.StatusCode);
        }

        var bases = recepcion.Value!.Detalles.GroupBy(d => d.LoteId).Select(g => (LoteId: g.Key, Cantidad: g.Sum(d => d.CantidadBase))).ToList();
        if (orden.Detalles.Any(d => d.CantidadRecibida * d.FactorUnidadBase > OrdenCompra.CantidadBaseMaxima))
        {
            return Result.Failure<Guid>(Error.Validation("OrdenCompra.Cantidad", "The received quantity is too large."));
        }

        foreach (var (loteId, cantidad) in bases)
        {
            var existente = await context.LotesEnSucursal.AsTracking()
                .FirstOrDefaultAsync(x => x.SucursalId == orden.SucursalId && x.LoteId == loteId, cancellationToken);
            if (existente is not null)
            {
                existente.AddStock(cantidad);
                continue;
            }

            var nuevo = InventarioSucursal.Create(orden.SucursalId, loteId, cantidad);
            if (nuevo.IsFailure)
            {
                return Result.Failure<Guid>(nuevo.Error);
            }

            _ = context.LotesEnSucursal.Add(nuevo.Value!);
        }

        _ = context.RecepcionesCompra.Add(recepcion.Value);
        var deuda = await RegistrarDeudaAsync(orden, recepcion.Value, cancellationToken);
        if (deuda.IsFailure)
        {
            return Result.Failure<Guid>(deuda.Error);
        }

        _ = await context.SaveChangesAsync(cancellationToken);

        if (orden.Estado == EstadoOrdenCompra.Recibida)
        {
            await CumplimientoProveedor.RecalcularAsync(context, orden.ProveedorId, cancellationToken);
        }

        return Result.Success(recepcion.Value.Id, 201);
    }

    private async Task<Result> RegistrarDeudaAsync(OrdenCompra orden, RecepcionCompra recepcion, CancellationToken cancellationToken)
    {
        var monto = Math.Round(recepcion.Detalles.Sum(d => d.CantidadBase * d.CostoUnitarioBase), 2, MidpointRounding.AwayFromZero);
        if (monto <= 0)
        {
            return Result.Success();
        }

        var dias = await context.Proveedores.Where(p => p.Id == orden.ProveedorId).Select(p => p.DiasCredito).FirstOrDefaultAsync(cancellationToken);
        var cuenta = CuentaPorPagar.Create(orden.ProveedorId, orden.SucursalId, orden.Id, recepcion.Id, recepcion.Documento, monto, FechaLocal.Hoy(), dias);
        if (cuenta.IsFailure)
        {
            return Result.Failure(cuenta.Error);
        }

        var creditos = await context.DevolucionesProveedor.AsTracking()
            .Where(d => d.ProveedorId == orden.ProveedorId && d.SaldoFavor > 0)
            .OrderBy(d => d.Fecha)
            .ToListAsync(cancellationToken);
        foreach (var credito in creditos)
        {
            credito.ConsumirSaldo(cuenta.Value!.Acreditar(credito.SaldoFavor));
        }

        _ = context.CuentasPorPagar.Add(cuenta.Value!);
        return Result.Success();
    }

    // Same rules as the manual stock entry: one lot per product and number, never expired or retained
    private async Task<Result<LoteInventario>> ResolverLoteAsync(
        Dictionary<(Guid, string), LoteInventario> lotes, Guid productoId, LineaRecepcionInput input, DateTimeOffset ahora, CancellationToken cancellationToken)
    {
        var numero = input.NumeroLote.Trim();
        var clave = (productoId, numero.ToUpperInvariant());

        if (!lotes.TryGetValue(clave, out var lote))
        {
            if (!await context.Medicamentos.AnyAsync(m => m.Id == productoId, cancellationToken))
            {
                return Result.Failure<LoteInventario>(Error.NotFound("Medicamento.NotFound", "A product of the order no longer exists."), 404);
            }

            lote = await context.LotesInventario.FirstOrDefaultAsync(l => l.ProductoId == productoId && l.NumeroLoteMfr == numero, cancellationToken);
            if (lote is null)
            {
                var creado = LoteInventario.Create(productoId, numero, null, input.FechaCaducidad);
                if (creado.IsFailure)
                {
                    return creado;
                }

                lote = creado.Value!;
                _ = context.LotesInventario.Add(lote);
            }
            else if (await context.DigemidInventarioCuarentena.AnyAsync(
                q => q.LoteId == lote.Id && q.DetalleDevId == null && q.EstadoResolucion == EstadoResolucionCuarentena.Retenido, cancellationToken))
            {
                return Result.Failure<LoteInventario>(Error.Validation("Inventario.Lote.Cuarentena", $"Lot {numero} is in quarantine and stock cannot be added to it."));
            }

            lotes[clave] = lote;
        }

        if (lote.FechaCaducidad.Date != input.FechaCaducidad.Date)
        {
            return Result.Failure<LoteInventario>(Error.Conflict("OrdenCompra.Lote.CaducidadDistinta", $"Lot {numero} already exists with another expiry date."), 409);
        }

        return lote.EstaVencido(ahora)
            ? Result.Failure<LoteInventario>(Error.Validation("Inventario.Lote.Vencido", $"Lot {numero} is expired and stock cannot be added to it."))
            : Result.Success(lote);
    }
}
