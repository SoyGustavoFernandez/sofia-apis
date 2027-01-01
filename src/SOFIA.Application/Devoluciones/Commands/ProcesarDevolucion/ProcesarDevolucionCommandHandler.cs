using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Extensions;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Devoluciones.Common;
using SOFIA.Application.Ventas.Common;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;

namespace SOFIA.Application.Devoluciones.Commands.ProcesarDevolucion;

public class ProcesarDevolucionCommandHandler(IApplicationDbContext dbContext, ICurrentUser currentUser) : IRequestHandler<ProcesarDevolucionCommand, Result<Guid>>
{
    private const string MotivoCuarentenaDevolucion = "Devolución de cliente";

    public async Task<Result<Guid>> Handle(ProcesarDevolucionCommand request, CancellationToken cancellationToken)
    {
        // The authorizer is whoever is logged in; a supervisor authorizes by signing in themselves
        var empleadoResult = currentUser.GetEmpleadoId();
        if (empleadoResult.IsFailure)
        {
            return Result.Failure<Guid>(empleadoResult.Error);
        }

        var sucursalResult = currentUser.GetSucursalId();
        if (sucursalResult.IsFailure)
        {
            return Result.Failure<Guid>(sucursalResult.Error);
        }

        var venta = await dbContext.Ventas
            .Include(v => v.Detalles)
            .Include(v => v.Servicios)
            .FirstOrDefaultAsync(v => v.Id == request.ComprobanteOrigenId, cancellationToken);

        if (venta == null)
        {
            return Result.Failure<Guid>(Error.NotFound("Venta.NotFound", "The original sale was not found."), 404);
        }

        if (venta.SucursalId != sucursalResult.Value)
        {
            return Result.Failure<Guid>(Error.Forbidden("Devolucion.Venta.OtraSucursal", "Only sales of your own branch can be returned."), 403);
        }

        // The refund leaves the caller's own open drawer at this branch, like any sale they collect
        var sesion = await dbContext.POSSesionesCaja
            .FirstOrDefaultAsync(s => s.EmpleadoId == empleadoResult.Value && s.SucursalId == sucursalResult.Value && s.EstadoSesion == EstadoSesion.Abierta && !s.IsDeleted, cancellationToken);

        if (sesion == null)
        {
            return Result.Failure<Guid>(Error.Validation("Devolucion.Caja.SinSesionAbierta", "You need an open cash register session to process a return."));
        }

        var documentosResult = await ResolveDocumentosFiscalesAsync(venta, cancellationToken);
        if (documentosResult.IsFailure)
        {
            return Result.Failure<Guid>(documentosResult.Error);
        }

        var (comprobanteOrigen, serieNc) = documentosResult.Value;

        var cantidadesADevolver = request.Detalles
            .GroupBy(d => d.DetalleVentaId)
            .ToDictionary(g => g.Key, g => g.Sum(d => d.CantidadDevuelta));

        var cantidadesYaDevueltas = await dbContext.GetCantidadesDevueltasAsync([.. venta.Detalles.Select(d => d.Id)], cancellationToken);

        var montoResult = venta.RegistrarDevolucion(cantidadesADevolver, cantidadesYaDevueltas);
        if (montoResult.IsFailure)
        {
            return Result.Failure<Guid>(montoResult.Error);
        }

        var detallesResult = BuildDomainDetalles(request.Detalles);
        if (detallesResult.IsFailure)
        {
            return Result.Failure<Guid>(detallesResult.Error);
        }

        var cabeceraResult = DevolucionCabecera.Create(
            comprobanteOrigen.Id,
            Guid.Empty,
            empleadoResult.Value,
            request.MotivoSunatCatalogo,
            request.SustentoDescriptivo,
            DateTime.UtcNow,
            detallesResult.Value!);

        if (cabeceraResult.IsFailure)
        {
            return Result.Failure<Guid>(cabeceraResult.Error);
        }

        var devolucion = cabeceraResult.Value!;

        var montoReembolso = await CalcularReembolsoAsync(venta, montoResult.Value, cancellationToken);
        var reembolsoResult = devolucion.RegistrarReembolso(sesion.Id, montoReembolso, request.MetodoReembolso);
        if (reembolsoResult.IsFailure)
        {
            return Result.Failure<Guid>(reembolsoResult.Error);
        }

        var reingresoResult = await RestoreInventoryAsync(request.Detalles, venta, cancellationToken);
        if (reingresoResult.IsFailure)
        {
            return Result.Failure<Guid>(reingresoResult.Error);
        }

        _ = dbContext.Devoluciones.Add(devolucion);

        var cuarentenaResult = QuarantineReturnedUnits(devolucion, venta, empleadoResult.Value);
        if (cuarentenaResult.IsFailure)
        {
            return Result.Failure<Guid>(cuarentenaResult.Error);
        }

        var ncResult = await GenerateCreditNoteAsync(venta, comprobanteOrigen, serieNc, devolucion, montoResult.Value, cantidadesADevolver, cancellationToken);
        if (ncResult.IsFailure)
        {
            return Result.Failure<Guid>(ncResult.Error);
        }

        _ = await dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success(devolucion.Id);
    }

    // The return credits the sale's boleta/factura in force (never a previous credit note nor a rejected one already replaced) through the branch's active NC series
    private async Task<Result<(SunatComprobanteEmitido Origen, SunatSerieFiscal SerieNc)>> ResolveDocumentosFiscalesAsync(Venta venta, CancellationToken cancellationToken)
    {
        var origen = await (
            from c in dbContext.SUNATComprobantesEmitidos
            join s in dbContext.SUNATSeriesFiscales on c.SerieId equals s.Id
            where c.TransaccionId == venta.Id && !c.IsDeleted && (s.TipoComprobante == TipoComprobante.Boleta || s.TipoComprobante == TipoComprobante.Factura)
            orderby c.FechaEmision descending
            select new { Comprobante = c, s.PrefijoSerie }).FirstOrDefaultAsync(cancellationToken);

        if (origen == null)
        {
            return Result.Failure<(SunatComprobanteEmitido, SunatSerieFiscal)>(Error.Validation("Devolucion.ComprobanteOrigen.NoEmitido", "The sale has no issued boleta or factura to credit."));
        }

        var serieNc = await ResolveSerieNotaCreditoAsync(venta.SucursalId, origen.PrefijoSerie, cancellationToken);

        return serieNc.IsFailure
            ? Result.Failure<(SunatComprobanteEmitido, SunatSerieFiscal)>(serieNc.Error)
            : Result.Success((origen.Comprobante, serieNc.Value!));
    }

    // The series with the letter of the credited document wins; only companies without electronic billing may fall back to the other one
    private async Task<Result<SunatSerieFiscal>> ResolveSerieNotaCreditoAsync(Guid sucursalId, string prefijoOrigen, CancellationToken cancellationToken)
    {
        var activas = await dbContext.SUNATSeriesFiscales
            .Where(s => s.SucursalId == sucursalId && s.TipoComprobante == TipoComprobante.NotaCredito && s.EstadoSerie == SunatSerieFiscal.EstadoActiva && !s.IsDeleted)
            .ToListAsync(cancellationToken);

        if (activas.Count == 0)
        {
            return Result.Failure<SunatSerieFiscal>(Error.Validation("Devolucion.SerieNotaCredito.NoConfigurada", "The branch has no active credit note series."));
        }

        var coincidente = activas.Find(s => s.PrefijoSerie[0] == prefijoOrigen[0]);
        if (coincidente is not null)
        {
            return Result.Success(coincidente);
        }

        var facturacionActiva = await dbContext.SUNATConfiguraciones.AnyAsync(c => c.Habilitado, cancellationToken);
        return facturacionActiva
            ? Result.Failure<SunatSerieFiscal>(Error.Validation("Devolucion.SerieNotaCredito.LetraNoCoincide", "The branch has no active credit note series with the letter of the credited document."))
            : Result.Success(activas[0]);
    }

    // The customer gets back only their share; the insurer-covered part of the credited amount is not paid out
    private async Task<decimal> CalcularReembolsoAsync(Venta venta, decimal montoDevuelto, CancellationToken cancellationToken)
    {
        if (venta.MontoTotalBruto <= 0)
        {
            return 0m;
        }

        var detalleIds = venta.Detalles.Select(d => d.Id).ToList();
        var montoCubierto = await dbContext.VentasReclamosSeguro
            .Where(r => detalleIds.Contains(r.DetalleVentaId) && !r.IsDeleted)
            .SumAsync(r => r.MontoCubierto, cancellationToken);

        var proporcionCliente = Math.Clamp((venta.MontoTotalBruto - montoCubierto) / venta.MontoTotalBruto, 0m, 1m);
        return Math.Round(montoDevuelto * proporcionCliente, 2);
    }

    private static Result<List<DevolucionDetalle>> BuildDomainDetalles(List<DevolucionDetalleDto> dtos)
    {
        var domainDetalles = new List<DevolucionDetalle>();

        foreach (var dto in dtos)
        {
            var detalleResult = DevolucionDetalle.Create(dto.DetalleVentaId, dto.CantidadDevuelta, dto.DestinoFisicoLogico);
            if (detalleResult.IsFailure)
            {
                return Result.Failure<List<DevolucionDetalle>>(detalleResult.Error);
            }

            domainDetalles.Add(detalleResult.Value!);
        }

        return Result.Success(domainDetalles);
    }

    private async Task<Result> RestoreInventoryAsync(List<DevolucionDetalleDto> dtos, Venta venta, CancellationToken cancellationToken)
    {
        foreach (var dto in dtos)
        {
            if (dto.DestinoFisicoLogico != DestinoDevolucion.Reingreso_Venta)
            {
                continue;
            }

            var ventaDetalle = venta.Detalles.First(d => d.Id == dto.DetalleVentaId);
            var inventario = await dbContext.LotesEnSucursal
                .FirstOrDefaultAsync(i => i.SucursalId == venta.SucursalId && i.LoteId == ventaDetalle.LoteId, cancellationToken);

            if (inventario is null)
            {
                return Result.Failure(await StockSucursalErrors.SinRegistroAsync(dbContext, ventaDetalle.LoteId, cancellationToken));
            }

            inventario.AddStock(dto.CantidadDevuelta);
            _ = dbContext.LotesEnSucursal.Update(inventario);
        }

        return Result.Success();
    }

    // Each quarantined line is recorded with its own quantity; being linked to a return it does not hold the rest of the lot
    private Result QuarantineReturnedUnits(DevolucionCabecera devolucion, Venta venta, Guid empleadoId)
    {
        foreach (var detalle in devolucion.Detalles.Where(d => d.DestinoFisicoLogico == DestinoDevolucion.Cuarentena_DIGEMID))
        {
            var loteId = venta.Detalles.First(d => d.Id == detalle.DetalleVentaId).LoteId;
            var result = DigemidInventarioCuarentena.Create(
                venta.SucursalId, loteId, detalle.Id, detalle.CantidadDevuelta,
                MotivoCuarentenaDevolucion, EstadoResolucionCuarentena.Retenido, empleadoId);

            if (result.IsFailure)
            {
                return Result.Failure(result.Error);
            }

            _ = dbContext.DigemidInventarioCuarentena.Add(result.Value!);
        }

        return Result.Success();
    }

    // The credit note bills only the returned lines and names the same customer as the document it reverses
    private async Task<Result> GenerateCreditNoteAsync(Venta venta, SunatComprobanteEmitido origen, SunatSerieFiscal serie, DevolucionCabecera devolucion, decimal montoDevuelto, IReadOnlyDictionary<Guid, decimal> cantidadesDevueltas, CancellationToken cancellationToken)
    {
        var correlativo = await dbContext.IncrementarCorrelativoSunatAsync(serie.Id, cancellationToken);

        // The credited amount keeps the affectation snapshot of each returned line
        var montos = MontosComprobante.Desglosar(
            from c in cantidadesDevueltas
            join d in venta.Detalles on c.Key equals d.Id
            select (d.AfectacionIgv, c.Value * d.PrecioFijadoUnidad),
            montoDevuelto);

        var ncResult = SunatComprobanteEmitido.Create(
            venta.Id, serie.Id, correlativo,
            origen.TipoDocIdentidadCliente, origen.NumeroIdentidadCliente, origen.RazonSocialCliente,
            montos.Gravado, montos.Exonerado, montos.Igv, montoDevuelto,
            null, EstadoComprobanteSunat.NoEnviado, null, null, null,
            DateTime.UtcNow,
            montos.Inafecto,
            origen.DireccionCliente,
            origen.EmisorRazonSocial,
            origen.EmisorRuc,
            origen.EmisorDireccion);

        if (ncResult.IsFailure)
        {
            return Result.Failure(ncResult.Error);
        }

        _ = dbContext.SUNATComprobantesEmitidos.Add(ncResult.Value!);
        return devolucion.Update(devolucion.ComprobanteOrigenId, ncResult.Value!.Id, devolucion.EmpleadoAutorizaId, devolucion.MotivoSunatCatalogo, devolucion.SustentoDescriptivo, devolucion.FechaDevolucion);
    }
}
