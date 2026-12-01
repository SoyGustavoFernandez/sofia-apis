using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Extensions;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;
using SOFIA.Application.Inventarios.Common;

namespace SOFIA.Application.Transferencias.Commands.DespacharTransferencia;

public class DespacharTransferenciaCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser) : IRequestHandler<DespacharTransferenciaCommand, Result>
{
    private async Task<Result> PrepararAsync(Transferencia cabecera, List<LoteDespachoDto>? lotes, CancellationToken cancellationToken)
    {
        var ahora = DateTimeOffset.UtcNow;
        if (cabecera.TransferenciaOriginalId.HasValue)
        {
            if (lotes is { Count: > 0 } || !await SolicitarRetorno.SolicitarRetornoCommandHandler.VerificarStockAsync(context, cabecera, ahora, cancellationToken))
            {
                return Result.Failure(Error.Validation("Transferencia.StockInsuficiente", "Full return stock is not available."));
            }

            return cabecera.DespacharRetorno(ahora);
        }
        if (lotes is null || lotes.Count == 0 || lotes.Any(item => item is null || item.Cantidad <= 0 || item.Cantidad > 99999999.9999m || decimal.Round(item.Cantidad, 4) != item.Cantidad) || lotes.Select(item => item.LoteId).Distinct().Count() != lotes.Count)
        {
            return Result.Failure(Error.Validation("Transferencia.Detalles", "Invalid lots or quantities."));
        }

        var lineas = await context.LineasSolicitudTransferencia.Where(linea => linea.TransferenciaId == cabecera.Id && linea.CantidadAceptada > 0).ToListAsync(cancellationToken);
        var pendiente = lineas.GroupBy(linea => linea.ProductoId).ToDictionary(grupo => grupo.Key, grupo => grupo.Sum(linea => linea.CantidadAceptada * linea.UnidadesPorPresentacion));
        foreach (var total in pendiente)
        {
            if (!await ReservasInventario.PermiteVentaAsync(context, cabecera.SucursalOrigenId, total.Key, total.Value, ahora, cancellationToken, excluir: cabecera.Id))
            {
                return Result.Failure(Error.Validation("Transferencia.StockInsuficiente", "Insufficient available stock for dispatch."));
            }
        }
        var detalles = new List<DetalleTransferencia>();
        foreach (var item in lotes)
        {
            var stock = await context.LotesEnSucursal.WhereVendibleEnSucursal(context.DigemidInventarioCuarentena, cabecera.SucursalOrigenId, ahora)
                .Where(inv => inv.LoteId == item.LoteId).Select(inv => new { inv.CantidadFisica, inv.Lote!.ProductoId }).SingleOrDefaultAsync(cancellationToken);
            if (stock is null || stock.CantidadFisica < item.Cantidad || pendiente.GetValueOrDefault(stock.ProductoId) < item.Cantidad)
            {
                return Result.Failure(Error.Validation("Transferencia.StockInsuficiente", "Invalid lot or quantity for this reservation."));
            }

            if (!await ReservasInventario.PermiteVentaAsync(context, cabecera.SucursalOrigenId, stock.ProductoId, item.Cantidad, ahora, cancellationToken, item.LoteId, stock.CantidadFisica, cabecera.Id))
            {
                return Result.Failure(Error.Validation("Transferencia.StockInsuficiente", "Stock is reserved for another transfer."));
            }

            pendiente[stock.ProductoId] -= item.Cantidad;
            detalles.Add(DetalleTransferencia.Create(item.LoteId, item.Cantidad).Value!);
        }
        if (pendiente.Values.Any(cantidad => cantidad != 0))
        {
            return Result.Failure(Error.Validation("Transferencia.Detalles", "Dispatch the accepted quantities."));
        }

        var resultado = cabecera.PrepararDespacho(detalles, ahora);
        if (resultado.IsFailure)
        {
            return resultado;
        }

        context.DetallesTransferencia.AddRange(detalles);
        foreach (var linea in lineas)
        {
            linea.LiberarReserva();
        }

        return Result.Success();
    }

    public async Task<Result> Handle(DespacharTransferenciaCommand request, CancellationToken cancellationToken)
    {
        // 1. Obtener transferencia con detalles
        var transferencia = await context.Transferencias
            .Include(t => t.Detalles)
            .FirstOrDefaultAsync(t => t.Id == request.Id && !t.IsDeleted, cancellationToken);

        if (transferencia == null)
        {
            return Result.Failure(Error.NotFound("Transferencia.NotFound", $"Transfer with ID {request.Id} does not exist."), 404);
        }

        var sucursalResult = currentUser.GetSucursalId();
        if (sucursalResult.IsFailure)
        {
            return Result.Failure(sucursalResult.Error);
        }

        if (sucursalResult.Value != transferencia.SucursalOrigenId)
        {
            return Result.Failure(Error.Forbidden("Transferencia.Forbidden", "Only staff from the origin branch can dispatch this transfer."));
        }

        // 3. Modificar estado en la entidad
        var dispatchResult = transferencia.SucursalIniciadoraId.HasValue
            ? await PrepararAsync(transferencia, request.Lotes, cancellationToken)
            : transferencia.Despachar();
        if (dispatchResult.IsFailure)
        {
            return dispatchResult;
        }

        // 4. Descontar stock de la sucursal de origen
        foreach (var detalle in transferencia.Detalles)
        {
            var inventario = await context.LotesEnSucursal
                .FirstOrDefaultAsync(x => x.LoteId == detalle.LoteId && x.SucursalId == transferencia.SucursalOrigenId, cancellationToken);

            if (inventario == null || inventario.CantidadFisica < detalle.CantidadEnviada)
            {
                return Result.Failure(Error.Validation("Transferencia.StockInsuficiente", $"Stock insuficiente para despachar el lote {detalle.LoteId}. Disponible: {inventario?.CantidadFisica ?? 0}"));
            }

            // Deduct stock
            inventario.UpdateStock(inventario.CantidadFisica - detalle.CantidadEnviada);
        }

        _ = await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
