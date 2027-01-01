using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Extensions;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;

namespace SOFIA.Application.Ventas.Common;

// First expired, first out: selling around an older lot is allowed, but it leaves a trace
public static class LoteAnterior
{
    // Call before the sale is saved, so the quantities read are the ones on the shelf before it
    public static async Task<bool> SeOmitioAsync(
        IApplicationDbContext context, Guid sucursalId, IReadOnlyCollection<DetalleVenta> detalles, CancellationToken cancellationToken)
    {
        var vendidoPorLote = detalles.GroupBy(d => d.LoteId).ToDictionary(g => g.Key, g => g.Sum(d => d.CantidadVendida));
        var loteIds = vendidoPorLote.Keys.ToList();
        var elegidos = await context.LotesInventario.AsNoTracking()
            .Where(l => loteIds.Contains(l.Id) && !l.SinControlStock)
            .Select(l => new { l.Id, l.ProductoId, l.FechaCaducidad })
            .ToListAsync(cancellationToken);
        var productoIds = elegidos.Select(l => l.ProductoId).Distinct().ToList();

        // Joined by hand so no navigation needs to be loaded
        var vencidoHasta = LoteInventario.UltimaCaducidadVencida(DateTimeOffset.UtcNow);
        var otros = await context.LotesInventario.AsNoTracking()
            .Where(l => productoIds.Contains(l.ProductoId) && !l.SinControlStock && l.FechaCaducidad > vencidoHasta
                     && !context.DigemidInventarioCuarentena.Any(q => q.LoteId == l.Id && q.DetalleDevId == null && q.EstadoResolucion == EstadoResolucionCuarentena.Retenido))
            .Select(l => new { l.Id, l.ProductoId, l.FechaCaducidad })
            .ToListAsync(cancellationToken);
        var anteriores = otros
            .Where(otro => elegidos.Any(e => e.ProductoId == otro.ProductoId && otro.FechaCaducidad < e.FechaCaducidad))
            .Select(otro => otro.Id)
            .ToList();
        if (anteriores.Count == 0)
        {
            return false;
        }

        var saldos = await context.LotesEnSucursal.AsNoTracking()
            .Where(x => x.SucursalId == sucursalId && anteriores.Contains(x.LoteId))
            .Select(x => new { x.LoteId, x.CantidadFisica })
            .ToListAsync(cancellationToken);

        return saldos.Any(saldo => saldo.CantidadFisica > vendidoPorLote.GetValueOrDefault(saldo.LoteId));
    }

    public static async Task RegistrarAsync(
        IApplicationDbContext context, ICurrentUser currentUser, Guid sucursalId, Venta venta, IReadOnlyCollection<DetalleVenta> detalles, CancellationToken cancellationToken)
    {
        var empleado = currentUser.GetEmpleadoId();
        if (empleado.IsSuccess && await SeOmitioAsync(context, sucursalId, detalles, cancellationToken))
        {
            var empresa = currentUser.GetEmpresaId();
            context.RegistrarEvento(empleado.Value, AuditTablas.Ventas, venta.Id, AuditEventos.VentaLoteOmitido, currentUser.ClientIpAddress, empresa.IsSuccess ? empresa.Value : null);
        }
    }
}
