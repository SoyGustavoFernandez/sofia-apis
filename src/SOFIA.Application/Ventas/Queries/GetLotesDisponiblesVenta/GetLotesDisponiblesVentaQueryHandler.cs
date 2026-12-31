using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Extensions;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Inventarios.Common;
using SOFIA.Domain.Common;

namespace SOFIA.Application.Ventas.Queries.GetLotesDisponiblesVenta;

public class GetLotesDisponiblesVentaQueryHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IRequestHandler<GetLotesDisponiblesVentaQuery, Result<List<LoteDisponibleVentaDto>>>
{
    private const int MaxLotes = 50;

    public async Task<Result<List<LoteDisponibleVentaDto>>> Handle(GetLotesDisponiblesVentaQuery request, CancellationToken cancellationToken)
    {
        var sucursalResult = currentUser.GetSucursalId();
        if (sucursalResult.IsFailure)
        {
            return Result.Failure<List<LoteDisponibleVentaDto>>(sucursalResult.Error);
        }

        if (!request.ProductoId.HasValue && string.IsNullOrWhiteSpace(request.ProductoNombre))
        {
            return Result.Failure<List<LoteDisponibleVentaDto>>(Error.Validation("Venta.LotesDisponibles.ProductoRequerido", "A product id or name is required."));
        }

        var query = context.LotesEnSucursal
            .AsNoTracking()
            .Where(x => x.Lote!.Producto != null)
            .WhereVendibleEnSucursal(context.DigemidInventarioCuarentena, sucursalResult.Value, DateTimeOffset.UtcNow)
            .WhereSinControlVigente(context);

        if (request.ProductoId.HasValue)
        {
            query = query.Where(x => x.Lote!.ProductoId == request.ProductoId.Value);
        }

        if (!string.IsNullOrWhiteSpace(request.ProductoNombre))
        {
            var term = request.ProductoNombre.ToLower();
            query = query.Where(x => x.Lote!.Producto!.NombreComercial.ToLower().Contains(term));
        }

        // First to expire first, so the cashier is offered the lot that should leave the shelf next.
        var ahora = DateTimeOffset.UtcNow;
        var reservas = ReservasInventario.Activas(context, sucursalResult.Value, ahora);
        var retornos = ReservasInventario.Retornos(context, sucursalResult.Value, ahora);
        var saldos = from stock in query
                     let producto = stock.Lote!.ProductoId
                     let fisico = query.Where(otro => otro.Lote!.ProductoId == producto).Sum(otro => otro.CantidadFisica)
                     let reservado = reservas.Where(linea => linea.ProductoId == producto).Sum(linea => (decimal?)(linea.CantidadAceptada * linea.UnidadesPorPresentacion)) ?? 0
                     let enRetorno = retornos.Where(detalle => detalle.Lote!.ProductoId == producto).Sum(detalle => (decimal?)detalle.CantidadEnviada) ?? 0
                     let loteEnRetorno = retornos.Where(detalle => detalle.LoteId == stock.LoteId).Sum(detalle => (decimal?)detalle.CantidadEnviada) ?? 0
                     let disponible = fisico - reservado - enRetorno
                     let disponibleLote = stock.CantidadFisica - loteEnRetorno
                     where disponible > 0 && disponibleLote > 0
                     orderby stock.Lote.FechaCaducidad, stock.Lote.NumeroLoteMfr
                     select new LoteDisponibleVentaDto(stock.Id, stock.LoteId, stock.Lote.NumeroLoteMfr, producto, stock.Lote.Producto!.NombreComercial,
                         stock.Lote.FechaCaducidad, disponible < disponibleLote ? disponible : disponibleLote, stock.Lote.Producto.PrecioVentaBase, stock.Lote.Producto.CondicionVenta, stock.Lote.SinControlStock);
        var lotes = await saldos.Take(MaxLotes).ToListAsync(cancellationToken);

        return Result.Success(lotes);
    }
}
