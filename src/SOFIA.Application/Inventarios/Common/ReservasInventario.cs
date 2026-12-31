using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;

namespace SOFIA.Application.Inventarios.Common;

public static class ReservasInventario
{
    public static IQueryable<LineaSolicitudTransferencia> Activas(IApplicationDbContext context, Guid sucursalId, DateTimeOffset ahora) =>
        from linea in context.LineasSolicitudTransferencia
        join cabecera in context.Transferencias on linea.TransferenciaId equals cabecera.Id
        where cabecera.SucursalOrigenId == sucursalId && linea.ReservaHasta > ahora
        select linea;

    public static IQueryable<DetalleTransferencia> Retornos(IApplicationDbContext context, Guid sucursalId, DateTimeOffset ahora, Guid? excluir = null) =>
        context.Transferencias.Where(cab => cab.TransferenciaOriginalId != null && cab.SucursalOrigenId == sucursalId && cab.EstadoLogistico == EstadoLogistico.Aprobada
            && cab.VenceEl > ahora && (excluir == null || cab.Id != excluir)).SelectMany(cab => cab.Detalles);

    public static async Task<bool> PermiteVentaAsync(IApplicationDbContext context, Guid sucursalId, Guid productoId, decimal cantidadBase, DateTimeOffset ahora, CancellationToken cancellationToken, Guid? loteId = null, decimal? saldoLote = null, Guid? excluir = null)
    {
        var reservado = await Activas(context, sucursalId, ahora).Where(linea => linea.ProductoId == productoId && (excluir == null || linea.TransferenciaId != excluir))
            .SumAsync(linea => (decimal?)(linea.CantidadAceptada * linea.UnidadesPorPresentacion), cancellationToken) ?? 0;
        var retornos = Retornos(context, sucursalId, ahora, excluir);
        if (loteId.HasValue && saldoLote.HasValue && saldoLote.Value - cantidadBase < (await retornos.Where(detalle => detalle.LoteId == loteId).SumAsync(detalle => (decimal?)detalle.CantidadEnviada, cancellationToken) ?? 0))
        {
            return false;
        }

        reservado += await retornos.Where(detalle => detalle.Lote!.ProductoId == productoId).SumAsync(detalle => (decimal?)detalle.CantidadEnviada, cancellationToken) ?? 0;
        if (reservado == 0)
        {
            return true;
        }

        var umbral = LoteInventario.UltimaCaducidadVencida(ahora);
        var elegibles = from stock in context.LotesEnSucursal.AsTracking()
                        join lote in context.LotesInventario on stock.LoteId equals lote.Id
                        where stock.SucursalId == sucursalId && lote.ProductoId == productoId && !lote.SinControlStock && lote.FechaCaducidad > umbral
                            && !context.DigemidInventarioCuarentena.Any(cuarentena => cuarentena.LoteId == lote.Id && cuarentena.DetalleDevId == null && cuarentena.EstadoResolucion == EstadoResolucionCuarentena.Retenido)
                        select stock;
        var saldos = await elegibles.ToListAsync(cancellationToken);
        return saldos.Sum(stock => stock.CantidadFisica) - reservado >= cantidadBase;
    }
}
