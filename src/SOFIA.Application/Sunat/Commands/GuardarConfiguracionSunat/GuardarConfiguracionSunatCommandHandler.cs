using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Application.Security;
using SOFIA.Application.Sunat.Common;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Sunat.Commands.GuardarConfiguracionSunat;

// Platform operator only: stores the billing credentials of any company, encrypted and bound to that company
public class GuardarConfiguracionSunatCommandHandler(IApplicationDbContext context, ICurrentUser currentUser, ISecretosSunat secretos)
    : IRequestHandler<GuardarConfiguracionSunatCommand, Result>
{
    public static readonly Error ApiKeyRequerida = Error.Validation("SunatConfiguracion.ApiKey.Requerida", "The API key is required to configure billing for the first time.");

    public async Task<Result> Handle(GuardarConfiguracionSunatCommand request, CancellationToken cancellationToken)
    {
        // Checked here too because this handler reaches outside the caller's tenant
        if (!currentUser.EsAdminPlataforma)
        {
            return Result.Failure(PlataformaAdminPolicy.RequiredError, 403);
        }

        var existe = await context.Empresas.IgnoreQueryFilters([QueryFilters.Tenant]).AnyAsync(e => e.Id == request.EmpresaId, cancellationToken);
        if (!existe)
        {
            return Result.Failure(Error.NotFound("Empresa.NotFound", "The company does not exist."), 404);
        }

        var config = await context.SUNATConfiguraciones
            .IgnoreQueryFilters([QueryFilters.Tenant])
            .FirstOrDefaultAsync(c => c.TenantId == request.EmpresaId, cancellationToken);

        var apiKey = request.ApiKey?.Trim();
        if (config is null && apiKey is null)
        {
            return Result.Failure(ApiKeyRequerida, 400);
        }

        var apiKeyCifrada = apiKey is null ? Result.Success(config!.ApiKeyCifrada) : secretos.Cifrar(apiKey, request.EmpresaId, PropositoSecretoSunat.ApiKey);
        var webhookCifrado = request.WebhookSecret?.Trim() is { } webhook
            ? secretos.Cifrar(webhook, request.EmpresaId, PropositoSecretoSunat.WebhookSecret)
            : Result.Success<string>(null!);
        if (!apiKeyCifrada.IsSuccess || !webhookCifrado.IsSuccess)
        {
            return Result.Failure(SunatErrores.FacturacionNoDisponible, 503);
        }

        var desdeUtc = request.DesdeUtc.Kind == DateTimeKind.Unspecified
            ? DateTime.SpecifyKind(request.DesdeUtc, DateTimeKind.Utc)
            : request.DesdeUtc.ToUniversalTime();

        if (config is null)
        {
            var nueva = SunatTenantConfig.Create(request.EmpresaId, apiKeyCifrada.Value, webhookCifrado.Value, request.Habilitado, desdeUtc);
            if (!nueva.IsSuccess)
            {
                return Result.Failure(nueva.Error);
            }

            _ = context.SUNATConfiguraciones.Add(nueva.Value);
        }
        else
        {
            var actualizada = config.Update(apiKeyCifrada.Value, webhookCifrado.Value, request.Habilitado, desdeUtc);
            if (actualizada.IsFailure)
            {
                return actualizada;
            }
        }

        _ = await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
