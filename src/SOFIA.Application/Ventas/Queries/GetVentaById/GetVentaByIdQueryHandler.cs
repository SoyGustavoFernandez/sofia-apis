using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Extensions;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Application.Devoluciones.Common;
using SOFIA.Application.Ventas.Common;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Ventas.Queries.GetVentaById;

public class GetVentaByIdQueryHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser) : IRequestHandler<GetVentaByIdQuery, Result<VentaConDetalleDto>>
{
    public async Task<Result<VentaConDetalleDto>> Handle(GetVentaByIdQuery request, CancellationToken cancellationToken)
    {
        var sucursalResult = currentUser.GetSucursalId();
        if (sucursalResult.IsFailure)
        {
            return Result.Failure<VentaConDetalleDto>(sucursalResult.Error);
        }

        var sucursalId = sucursalResult.Value;

        var venta = await context.Ventas
            .AsNoTracking()
            .Include(v => v.Empleado)
            .Include(v => v.EmpleadoVerificaReceta)
            .Include(v => v.Cliente)
            .Include(v => v.Pagos)
            .Include(v => v.Servicios)
            .Include(v => v.Detalles)
                .ThenInclude(d => d.Lote)
                    .ThenInclude(l => l!.Producto)
            .Include(v => v.Detalles)
                .ThenInclude(d => d.PresentacionVenta)
            .FirstOrDefaultAsync(v => v.Id == request.Id, cancellationToken);

        // The latest one is in force, an earlier one was rejected by SUNAT and replaced
        var comprobante = await context.SUNATComprobantesEmitidos
            .Include(c => c.Serie)
            .Where(c => c.TransaccionId == request.Id && !c.IsDeleted)
            .Where(ComprobanteVentaFilters.EsBoletaOFactura)
            .OrderByDescending(c => c.FechaEmision)
            .FirstOrDefaultAsync(cancellationToken);

        if (venta == null)
        {
            return Result.Failure<VentaConDetalleDto>(Error.NotFound("Venta.NotFound", $"Sale with ID {request.Id} was not found."), 404);
        }

        if (venta.SucursalId != sucursalId)
        {
            return Result.Failure<VentaConDetalleDto>(Error.Forbidden("Venta.Forbidden", "You are not allowed to view this sale."));
        }

        var cantidadesDevueltas = await context.GetCantidadesDevueltasAsync([.. venta.Detalles.Select(d => d.Id)], cancellationToken);
        var devoluciones = comprobante != null ? await GetDevolucionesAsync(comprobante.Id, cancellationToken) : [];
        var emisor = comprobante != null ? await GetEmisorAsync(comprobante, venta.SucursalId, cancellationToken) : null;

        // A service deleted from the catalog keeps its name on past sales
        var servicioIds = venta.Servicios.Select(s => s.ServicioId).ToList();
        var nombresServicio = await context.ServiciosCatalogo.IgnoreQueryFilters([QueryFilters.SoftDelete]).AsNoTracking()
            .Where(s => servicioIds.Contains(s.Id))
            .ToDictionaryAsync(s => s.Id, s => s.Nombre, cancellationToken);

        var codigoVenta = comprobante != null
            ? $"{comprobante.Serie?.PrefijoSerie}-{comprobante.NumeroCorrelativo:D8}"
            : venta.Id.ToString()[..8].ToUpper();

        var dto = new VentaConDetalleDto(
            venta.Id,
            codigoVenta,
            venta.FechaHoraUtc,
            venta.MontoTotalBruto,
            venta.Estado.ToString(),
            venta.MotivoAnulacion,
            venta.Empleado != null ? $"{venta.Empleado.Nombres} {venta.Empleado.Apellido_Paterno}" : "N/A",
            venta.ClienteId,
            venta.Cliente?.NombreApellidos ?? "Público General",
            venta.Cliente?.DocIdentidadGub,
            [.. venta.Detalles.Select(d => new VentaDetalleDto(
                d.Id,
                d.LoteId,
                d.Lote?.Producto?.NombreComercial ?? "Producto desconocido",
                d.Lote?.NumeroLoteMfr ?? "N/A",
                d.CantidadVendida,
                d.PrecioFijadoUnidad,
                d.CantidadVendida * d.PrecioFijadoUnidad,
                d.PresentacionVentaId,
                d.PresentacionVenta?.Descripcion,
                d.CantidadEnPresentacion,
                d.RecetaId,
                cantidadesDevueltas.GetValueOrDefault(d.Id),
                d.Lote?.Producto?.CondicionVenta,
                d.PrecioLista,
                d.DescuentoMotivo
            ))],
            comprobante != null ? new ComprobanteDto(
                comprobante.Serie?.TipoComprobante.ToString() ?? "Boleta",
                $"{comprobante.Serie?.PrefijoSerie}-{comprobante.NumeroCorrelativo:D8}",
                comprobante.EstadoAceptacion,
                comprobante.UrlPublicaVerificacion,
                comprobante.RutaArchivoXml,
                comprobante.RutaArchivoCdr,
                emisor?.RazonSocial,
                emisor?.Ruc,
                emisor?.Direccion,
                comprobante.TipoDocIdentidadCliente,
                comprobante.NumeroIdentidadCliente,
                comprobante.RazonSocialCliente
            ) : null,
            [.. venta.Pagos.Select(p => new VentaPagoDto(
                p.Id,
                p.MetodoPago.ToString(),
                p.MontoPagado,
                p.ReferenciaOperacion,
                p.FechaPago
            ))],
            devoluciones,
            venta.Cliente?.TipoDocumento,
            venta.EmpleadoVerificaReceta != null ? $"{venta.EmpleadoVerificaReceta.Nombres} {venta.EmpleadoVerificaReceta.Apellido_Paterno}" : null,
            venta.FechaVerificacionReceta,
            [.. venta.Servicios.Select(s => new VentaServicioDto(s.Id, nombresServicio.GetValueOrDefault(s.ServicioId) ?? "-", s.Precio))]
        );

        return Result.Success(dto);
    }

    // The issuer saved with the document wins; the live company only fills what an older document lacks
    private async Task<EmisorComprobante?> GetEmisorAsync(SunatComprobanteEmitido comprobante, Guid sucursalId, CancellationToken cancellationToken)
    {
        if (comprobante.EmisorRazonSocial is not null && comprobante.EmisorRuc is not null && comprobante.EmisorDireccion is not null)
        {
            return new EmisorComprobante(comprobante.EmisorRazonSocial, comprobante.EmisorRuc, comprobante.EmisorDireccion);
        }

        var actual = await VentaComprobanteGenerator.GetEmisorAsync(context, sucursalId, cancellationToken);
        return actual is null
            ? null
            : new EmisorComprobante(comprobante.EmisorRazonSocial ?? actual.RazonSocial, comprobante.EmisorRuc ?? actual.Ruc, comprobante.EmisorDireccion ?? actual.Direccion);
    }

    // Returns credit the sale's boleta/factura; each one carries the credit note issued for it
    private async Task<List<VentaDevolucionDto>> GetDevolucionesAsync(Guid comprobanteId, CancellationToken cancellationToken)
    {
        var devoluciones = await context.Devoluciones
            .AsNoTracking()
            .Where(d => d.ComprobanteOrigenId == comprobanteId && !d.IsDeleted)
            .OrderBy(d => d.FechaDevolucion)
            .ToListAsync(cancellationToken);

        var ncIds = devoluciones.Where(d => d.ComprobanteNcId.HasValue).Select(d => d.ComprobanteNcId!.Value).ToList();
        var notasCredito = await context.SUNATComprobantesEmitidos
            .AsNoTracking()
            .Include(c => c.Serie)
            .Where(c => ncIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, cancellationToken);

        return [.. devoluciones.Select(d => new VentaDevolucionDto(
            d.Id,
            d.FechaDevolucion,
            d.ComprobanteNcId.HasValue && notasCredito.TryGetValue(d.ComprobanteNcId.Value, out var nc)
                ? $"{nc.Serie?.PrefijoSerie}-{nc.NumeroCorrelativo:D8}"
                : null,
            d.MontoReembolsado,
            d.MetodoReembolso?.ToString()))];
    }
}
