using MediatR;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Sunat.Common;
using SOFIA.Application.Sunat.Contracts;
using SOFIA.Domain.Common;
using SOFIA.Domain.Enums;

namespace SOFIA.Application.Sunat.Queries.GetSunatArchivo;

// Proxy to the billing API with the company's own key, which never leaves the server
public class GetSunatArchivoQueryHandler(IApplicationDbContext context, ICurrentUser currentUser, ISunatBillingClient client, ISecretosSunat secretos)
    : IRequestHandler<GetSunatArchivoQuery, Result<SunatFile>>
{
    public async Task<Result<SunatFile>> Handle(GetSunatArchivoQuery request, CancellationToken cancellationToken)
    {
        var acceso = await SunatComprobanteAcceso.ResolverAsync(context, currentUser, request.ComprobanteId, false, cancellationToken);
        if (!acceso.IsSuccess)
        {
            return Result.Failure<SunatFile>(acceso.Error, acceso.StatusCode);
        }

        // The billing API matches the format case-sensitively, so it is normalized here
        var formato = string.IsNullOrWhiteSpace(request.Formato) ? acceso.Value.FormatoImpresion : request.Formato.Trim().ToLowerInvariant();
        if (request.Tipo == TipoArchivoSunat.Pdf && !FormatoImpresion.EsValido(formato))
        {
            return Result.Failure<SunatFile>(SunatErrores.FormatoInvalido, 400);
        }

        if (acceso.Value.Envio?.DocumentoApiId is not { } documentoId)
        {
            return Result.Failure<SunatFile>(SunatErrores.DocumentoNoDisponible, 409);
        }

        var apiKey = await SunatCredenciales.ApiKeyAsync(context, client, secretos, acceso.Value.Comprobante.TenantId, cancellationToken);
        if (!apiKey.IsSuccess)
        {
            return Result.Failure<SunatFile>(apiKey.Error, apiKey.StatusCode);
        }

        var respuesta = request.Tipo switch
        {
            TipoArchivoSunat.Xml => await client.DescargarXmlAsync(documentoId, apiKey.Value, cancellationToken),
            TipoArchivoSunat.Cdr => await client.DescargarCdrAsync(documentoId, apiKey.Value, cancellationToken),
            TipoArchivoSunat.Pdf => await client.DescargarPdfAsync(documentoId, formato, apiKey.Value, cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(request), request.Tipo, "Unknown file type.")
        };

        return respuesta.Result;
    }
}
