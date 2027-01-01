using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Application.Sunat.Common;
using SOFIA.Domain.Common;

namespace SOFIA.Application.Sunat.Queries.GetSunatEstadoComprobante;

public class GetSunatEstadoComprobanteQueryHandler(IApplicationDbContext context, ICurrentUser currentUser, ISunatBillingClient client)
    : IRequestHandler<GetSunatEstadoComprobanteQuery, Result<SunatEstadoComprobanteDto>>
{
    public async Task<Result<SunatEstadoComprobanteDto>> Handle(GetSunatEstadoComprobanteQuery request, CancellationToken cancellationToken)
    {
        var acceso = await SunatComprobanteAcceso.ResolverAsync(context, currentUser, request.ComprobanteId, false, cancellationToken);
        if (!acceso.IsSuccess)
        {
            return Result.Failure<SunatEstadoComprobanteDto>(acceso.Error, acceso.StatusCode);
        }

        var (comprobante, _, formato, envio) = acceso.Value;
        var serie = await context.SUNATSeriesFiscales.IgnoreQueryFilters([QueryFilters.SoftDelete]).AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == comprobante.SerieId, cancellationToken);
        var habilitada = await SunatComprobanteAcceso.FacturacionHabilitadaAsync(context, client, cancellationToken);
        var reemplazado = await context.SUNATComprobantesEmitidos.AnyAsync(c => c.ReemplazaComprobanteId == comprobante.Id, cancellationToken);

        return Result.Success(SunatComprobanteAcceso.ToDto(comprobante, serie, envio, formato, habilitada, reemplazado));
    }
}
