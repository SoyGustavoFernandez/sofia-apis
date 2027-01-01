using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Application.Sunat.Common;
using SOFIA.Domain.Common;
using SOFIA.Domain.Enums;

namespace SOFIA.Application.Sunat.Commands.EmitirNotaAnulacionSunat;

// The sale was already voided and refunded in SOFIA: only the credit note with reason 01 is missing, stock and cash are not touched
public class EmitirNotaAnulacionSunatCommandHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IRequestHandler<EmitirNotaAnulacionSunatCommand, Result<ComprobanteReemitidoDto>>
{
    public async Task<Result<ComprobanteReemitidoDto>> Handle(EmitirNotaAnulacionSunatCommand request, CancellationToken cancellationToken)
    {
        var acceso = await SunatComprobanteAcceso.ResolverAsync(context, currentUser, request.ComprobanteId, true, cancellationToken);
        if (!acceso.IsSuccess)
        {
            return Result.Failure<ComprobanteReemitidoDto>(acceso.Error, acceso.StatusCode);
        }

        var (origen, sucursalId, _, envio) = acceso.Value;
        if (envio is null)
        {
            return Result.Failure<ComprobanteReemitidoDto>(SunatErrores.EnvioNoEncontrado, 404);
        }

        if (!await context.SUNATConfiguraciones.AnyAsync(c => c.Habilitado, cancellationToken))
        {
            return Result.Failure<ComprobanteReemitidoDto>(SunatErrores.FacturacionNoConfigurada, 409);
        }

        // The state is a concurrency token, so two requests can never issue two notes
        var cierre = envio.CerrarBajaConNota();
        if (cierre.IsFailure)
        {
            return Result.Failure<ComprobanteReemitidoDto>(cierre.Error, cierre.StatusCode);
        }

        var serieOrigen = await context.SUNATSeriesFiscales.IgnoreQueryFilters([QueryFilters.SoftDelete]).AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == origen.SerieId, cancellationToken);
        var serie = serieOrigen is null
            ? null
            : await SunatComprobanteAcceso.SerieActivaAsync(context, sucursalId, TipoComprobante.NotaCredito, serieOrigen.PrefijoSerie[0], null, cancellationToken);
        if (serie is null)
        {
            context.DescartarCambios();
            return Result.Failure<ComprobanteReemitidoDto>(SunatErrores.SerieNoActiva);
        }

        var numero = await context.IncrementarCorrelativoSunatAsync(serie.Id, cancellationToken);
        var nota = origen.CrearNotaDeAnulacion(serie.Id, numero);
        if (nota.IsFailure)
        {
            context.DescartarCambios();
            return Result.Failure<ComprobanteReemitidoDto>(nota.Error);
        }

        _ = context.SUNATComprobantesEmitidos.Add(nota.Value);
        _ = await context.SaveChangesAsync(cancellationToken);
        return Result.Success(new ComprobanteReemitidoDto(nota.Value.Id, $"{serie.PrefijoSerie}-{numero:D8}"));
    }
}
