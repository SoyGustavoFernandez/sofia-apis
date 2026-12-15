using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Extensions;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Inventarios.Common;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Magistrales.Commands.IniciarOrdenMagistral;

public class IniciarOrdenMagistralCommandHandler(IApplicationDbContext dbContext, ICurrentUser currentUser) : IRequestHandler<IniciarOrdenMagistralCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(IniciarOrdenMagistralCommand request, CancellationToken cancellationToken)
    {
        // The preparing chemist and the branch whose stock is consumed come from the session
        var sucursalResult = currentUser.GetSucursalId();
        if (sucursalResult.IsFailure)
        {
            return Result.Failure<Guid>(sucursalResult.Error);
        }

        var empleadoResult = currentUser.GetEmpleadoId();
        if (empleadoResult.IsFailure)
        {
            return Result.Failure<Guid>(empleadoResult.Error);
        }

        var sucursalId = sucursalResult.Value;

        if (!await dbContext.Medicamentos.AnyAsync(m => m.Id == request.ProductoResultanteId, cancellationToken))
        {
            return Result.Failure<Guid>(Error.NotFound("Medicamento.NotFound", "The specified product does not exist."), 404);
        }

        if (request.RecetaId is { } recetaId
            && !await dbContext.Recetas.AnyAsync(r => r.Id == recetaId, cancellationToken))
        {
            return Result.Failure<Guid>(Error.NotFound("RecetaMedica.NotFound", "Medical prescription not found."), 404);
        }

        // 1. Create production order
        var ordenResult = MagistralOrdenProduccion.Create(
            sucursalId,
            request.RecetaId,
            request.ProductoResultanteId,
            null, // LoteGeneradoId is null until completed
            request.CantidadProducida,
            empleadoResult.Value,
            MagistralOrdenProduccion.EstadoIniciada,
            DateTime.UtcNow
        );

        if (ordenResult.IsFailure)
        {
            return Result.Failure<Guid>(ordenResult.Error);
        }

        var orden = ordenResult.Value;
        var ahora = DateTimeOffset.UtcNow;

        // 2. Descontar Insumos y Guardar Consumos
        foreach (var dto in request.Consumos)
        {
            // Only the operator's own branch stock may be consumed
            var inventario = await dbContext.LotesEnSucursal
                .Include(i => i.Lote)
                .FirstOrDefaultAsync(i => i.Id == dto.InventarioSucursalId && i.SucursalId == sucursalId, cancellationToken);

            if (inventario == null)
            {
                return Result.Failure<Guid>(Error.NotFound("Inventario.NotFound", $"Inventario ID {dto.InventarioSucursalId} no encontrado."), 404);
            }

            var insumoResult = await ValidateDisponibleAsync(inventario, dto, sucursalId, ahora, cancellationToken);
            if (insumoResult.IsFailure)
            {
                return Result.Failure<Guid>(insumoResult.Error);
            }

            // Deduct inventory
            inventario.UpdateStock(inventario.CantidadFisica - dto.CantidadConsumida);
            _ = dbContext.LotesEnSucursal.Update(inventario);

            // Record consumption
            var consumoResult = MagistralConsumoInsumo.Create(
                orden!.Id,
                inventario.LoteId,
                dto.CantidadConsumida,
                "UND"
            );

            if (consumoResult.IsFailure)
            {
                return Result.Failure<Guid>(consumoResult.Error);
            }

            // (OrdenProduccionId already set in Create)
            // orden._consumos is private, but EF tracks it if we save it directly via DbContext or through the navigation property
            _ = _ = dbContext.MagistralesConsumosInsumo.Add(consumoResult.Value!);
        }

        _ = _ = dbContext.MagistralesOrdenesProduccion.Add(orden!);
        _ = await dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success(orden!.Id);
    }

    // Units promised to another branch cannot be consumed
    private async Task<Result> ValidateDisponibleAsync(InventarioSucursal inventario, InsumoDto dto, Guid sucursalId, DateTimeOffset ahora, CancellationToken cancellationToken)
    {
        var insumo = ValidateInsumo(inventario, dto, ahora);
        if (insumo.IsFailure)
        {
            return insumo;
        }

        if (await CuarentenaLote.EstaRetenidoAsync(dbContext, inventario.LoteId, cancellationToken))
        {
            return Result.Failure(Error.Validation("Magistral.Insumo.Cuarentena", $"Lot {inventario.LoteId} is in quarantine and cannot be used as an input."));
        }

        var libre = await ReservasInventario.PermiteVentaAsync(dbContext, sucursalId, inventario.Lote!.ProductoId, dto.CantidadConsumida, ahora, cancellationToken, inventario.LoteId, inventario.CantidadFisica);
        return libre ? Result.Success() : Result.Failure(Error.Validation("Inventario.StockReservado", "Stock is reserved for another branch."));
    }

    // Same rule as the sale flow: an input lot is usable through the end of its expiry day, and only up to the stock on hand
    private static Result ValidateInsumo(InventarioSucursal inventario, InsumoDto dto, DateTimeOffset ahora)
    {
        if (inventario.Lote is null || inventario.Lote.EstaVencido(ahora))
        {
            return Result.Failure(Error.Validation("Magistral.Insumo.LoteVencido", $"The inventory lot {dto.InventarioSucursalId} is expired and cannot be used as an ingredient."));
        }

        return inventario.CantidadFisica < dto.CantidadConsumida
            ? Result.Failure(Error.Validation("Inventario.StockInsuficiente", $"Insufficient stock for inventory {dto.InventarioSucursalId}. Current stock: {inventario.CantidadFisica}"))
            : Result.Success();
    }
}
