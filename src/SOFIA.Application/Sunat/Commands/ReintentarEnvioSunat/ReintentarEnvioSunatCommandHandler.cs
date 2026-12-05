using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Sunat.Common;
using SOFIA.Application.Sunat.Envios;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Sunat.Commands.ReintentarEnvioSunat;

// Puts a failed delivery back in the queue (a pending one only wakes up); the worker sends it, never this request
public class ReintentarEnvioSunatCommandHandler(IApplicationDbContext context, ICurrentUser currentUser, SunatPayloadBuilder builder)
    : IRequestHandler<ReintentarEnvioSunatCommand, Result>
{
    public static readonly Error IdentidadCambiada = Error.Conflict("SunatEnvio.Identidad.Cambiada", "The rebuilt document no longer matches the stored delivery.");
    public static readonly Error BorradorIncompleto = Error.Validation("SunatEnvio.Peticion.Invalida", "The document could not be rebuilt.");

    public async Task<Result> Handle(ReintentarEnvioSunatCommand request, CancellationToken cancellationToken)
    {
        var acceso = await SunatComprobanteAcceso.ResolverAsync(context, currentUser, request.ComprobanteId, true, cancellationToken);
        if (!acceso.IsSuccess)
        {
            return Result.Failure(acceso.Error, acceso.StatusCode);
        }

        var (comprobante, _, _, envio) = acceso.Value;
        if (envio is null)
        {
            return Result.Failure(SunatErrores.EnvioNoEncontrado, 404);
        }

        var config = await context.SUNATConfiguraciones.AsNoTracking()
            .FirstOrDefaultAsync(c => c.TenantId == envio.TenantId && c.Habilitado, cancellationToken);
        if (config is null)
        {
            return Result.Failure(SunatErrores.FacturacionNoConfigurada, 409);
        }

        var reintento = envio.ReintentarManualmente();
        if (!reintento.IsSuccess)
        {
            return Result.Failure(reintento.Error, reintento.StatusCode);
        }

        // The API never saw this document, so a fixed master record or a mapping bug fix reaches the payload
        var reconstruido = reintento.Value ? await ReconstruirAsync(comprobante, envio, config.DesdeUtc, cancellationToken) : Result.Success();
        if (reconstruido.IsFailure)
        {
            // Nothing is stored: the delivery stays failed with its last code
            context.DescartarCambios();
            return reconstruido;
        }

        _ = await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    private async Task<Result> ReconstruirAsync(SunatComprobanteEmitido comprobante, SunatEnvio envio, DateTime desdeUtc, CancellationToken cancellationToken)
    {
        var borrador = await builder.ConstruirAsync(comprobante, envio.TenantId!.Value, desdeUtc, cancellationToken);
        if (!borrador.EsValido)
        {
            return Result.Failure(borrador.Error ?? BorradorIncompleto, 422);
        }

        // The external id is the idempotency key, a different one would bill the operation twice
        if (borrador.ExternalId != envio.ExternalId)
        {
            return Result.Failure(IdentidadCambiada, 409);
        }

        var actualizado = envio.ActualizarPayload(borrador.Ruta!, borrador.PayloadJson!);
        return actualizado.IsSuccess ? actualizado : Result.Failure(actualizado.Error, actualizado.StatusCode == 400 ? 422 : actualizado.StatusCode);
    }
}
