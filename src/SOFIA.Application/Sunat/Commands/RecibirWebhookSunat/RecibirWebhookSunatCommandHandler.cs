using System.Text.Json;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Sunat.Commands.RecibirWebhookSunat;

// The event is only a wake-up call: the worker reads the real state from the API, so duplicates and reordering are harmless
public class RecibirWebhookSunatCommandHandler(IApplicationDbContext context, ISecretosSunat secretos) : IRequestHandler<RecibirWebhookSunatCommand, Result>
{
    public const string PrefijoBaja = "baja-";

    public static readonly Error FirmaInvalida = Error.Unauthorized("SunatWebhook.Firma.Invalida", "The webhook signature is not valid.");
    public static readonly Error CuerpoInvalido = Error.Validation("SunatWebhook.Cuerpo.Invalido", "The webhook body is not a valid event.");

    public async Task<Result> Handle(RecibirWebhookSunatCommand request, CancellationToken cancellationToken)
    {
        var config = await context.SUNATConfiguraciones
            .IgnoreQueryFilters([QueryFilters.Tenant])
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.TenantId == request.EmpresaId && c.Habilitado, cancellationToken);

        // A disabled company, a missing secret and a wrong signature answer the same, so nothing is disclosed
        var secreto = config?.WebhookSecretCifrado is { } cifrado ? secretos.Descifrar(cifrado, request.EmpresaId, PropositoSecretoSunat.WebhookSecret) : null;
        if (secreto is not { IsSuccess: true } || !SunatWebhookFirma.EsValida(request.FirmaWebhook, secreto.Value, request.Cuerpo, DateTimeOffset.UtcNow))
        {
            return Result.Failure(FirmaInvalida, 401);
        }

        if (!TryLeerEvento(request.Cuerpo, out var externalId, out var documentoId))
        {
            return Result.Failure(CuerpoInvalido, 400);
        }

        // A void batch uses "baja-{externalId of the sale}", the delivery row is the sale's one
        if (externalId?.StartsWith(PrefijoBaja, StringComparison.Ordinal) == true)
        {
            externalId = externalId[PrefijoBaja.Length..];
        }

        if (externalId is null && documentoId is null)
        {
            return Result.Success();
        }

        var envio = await context.SUNATEnvios
            .IgnoreQueryFilters([QueryFilters.Tenant])
            .Where(e => e.TenantId == request.EmpresaId)
            .Where(e => (externalId != null && e.ExternalId == externalId) || (documentoId != null && e.DocumentoApiId == documentoId))
            .FirstOrDefaultAsync(cancellationToken);

        if (envio is null || !envio.EstaEnCola)
        {
            return Result.Success();
        }

        envio.Despertar();
        try
        {
            _ = await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // The worker moved it meanwhile, which is exactly what the wake-up asked for
            context.DescartarCambios();
        }

        return Result.Success();
    }

    // Only "data.externalId" and "data.documentId" are read, any other shape of signed JSON is a client error and never a 500
    public static bool TryLeerEvento(byte[] cuerpo, out string? externalId, out Guid? documentoId)
    {
        externalId = null;
        documentoId = null;
        try
        {
            using var evento = JsonDocument.Parse(cuerpo, new JsonDocumentOptions { MaxDepth = 16 });
            if (evento.RootElement.ValueKind != JsonValueKind.Object
                || !evento.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            if (data.TryGetProperty("externalId", out var id) && id.ValueKind == JsonValueKind.String)
            {
                var valor = id.GetString();
                externalId = string.IsNullOrWhiteSpace(valor) || valor.Length > SunatEnvio.ExternalIdMaxLength + PrefijoBaja.Length ? null : valor;
            }

            if (data.TryGetProperty("documentId", out var doc) && doc.ValueKind == JsonValueKind.String && doc.TryGetGuid(out var guid))
            {
                documentoId = guid;
            }

            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
