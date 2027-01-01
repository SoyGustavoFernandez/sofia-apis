using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Extensions;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Application.Sunat.Common;
using SOFIA.Domain.Common;

namespace SOFIA.Application.Sunat.Queries.GetSunatEstadoVenta;

public class GetSunatEstadoVentaQueryHandler(IApplicationDbContext context, ICurrentUser currentUser, ISunatBillingClient client)
    : IRequestHandler<GetSunatEstadoVentaQuery, Result<SunatEstadoVentaDto>>
{
    public async Task<Result<SunatEstadoVentaDto>> Handle(GetSunatEstadoVentaQuery request, CancellationToken cancellationToken)
    {
        var sucursal = currentUser.GetSucursalId();
        if (sucursal.IsFailure)
        {
            return Result.Failure<SunatEstadoVentaDto>(sucursal.Error, 403);
        }

        var sucursalVenta = await context.Ventas.AsNoTracking()
            .Where(v => v.Id == request.VentaId)
            .Select(v => (Guid?)v.SucursalId)
            .FirstOrDefaultAsync(cancellationToken);
        if (sucursalVenta is null)
        {
            return Result.Failure<SunatEstadoVentaDto>(SunatErrores.VentaNoEncontrada, 404);
        }

        if (sucursalVenta != sucursal.Value)
        {
            return Result.Failure<SunatEstadoVentaDto>(SunatErrores.VentaOtraSucursal, 403);
        }

        var comprobantes = await context.SUNATComprobantesEmitidos.AsNoTracking()
            .Where(c => c.TransaccionId == request.VentaId && !c.IsDeleted)
            .OrderBy(c => c.FechaEmision)
            .ToListAsync(cancellationToken);
        var ids = comprobantes.Select(c => c.Id).ToList();
        var serieIds = comprobantes.Select(c => c.SerieId).Distinct().ToList();
        var series = await context.SUNATSeriesFiscales.IgnoreQueryFilters([QueryFilters.SoftDelete]).AsNoTracking()
            .Where(s => serieIds.Contains(s.Id))
            .ToDictionaryAsync(s => s.Id, cancellationToken);
        var envios = await context.SUNATEnvios.AsNoTracking()
            .Where(e => ids.Contains(e.ComprobanteId))
            .ToDictionaryAsync(e => e.ComprobanteId, cancellationToken);

        var formato = await SunatComprobanteAcceso.FormatoDeSucursalAsync(context, sucursalVenta.Value, cancellationToken);
        var habilitada = await SunatComprobanteAcceso.FacturacionHabilitadaAsync(context, client, cancellationToken);
        var reemplazados = comprobantes.Select(c => c.ReemplazaComprobanteId).ToHashSet();
        var dtos = comprobantes
            .Select(c => SunatComprobanteAcceso.ToDto(c, series.GetValueOrDefault(c.SerieId), envios.GetValueOrDefault(c.Id), formato, habilitada, reemplazados.Contains(c.Id)))
            .ToList();

        return Result.Success(new SunatEstadoVentaDto(request.VentaId, habilitada, formato, dtos));
    }
}
