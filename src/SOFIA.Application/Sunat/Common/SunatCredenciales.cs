using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Domain.Common;

namespace SOFIA.Application.Sunat.Common;

// API key of the caller's company for on-demand calls, the failure never tells why the secret could not be opened
public static class SunatCredenciales
{
    public static async Task<Result<string>> ApiKeyAsync(
        IApplicationDbContext context, ISunatBillingClient client, ISecretosSunat secretos, Guid? empresaId, CancellationToken cancellationToken)
    {
        if (!client.Habilitado)
        {
            return Result.Failure<string>(SunatErrores.FacturacionNoDisponible, 503);
        }

        var config = empresaId is { } id
            ? await context.SUNATConfiguraciones.AsNoTracking().FirstOrDefaultAsync(c => c.TenantId == id && c.Habilitado, cancellationToken)
            : null;
        if (config is null)
        {
            return Result.Failure<string>(SunatErrores.FacturacionNoConfigurada, 409);
        }

        var apiKey = secretos.Descifrar(config.ApiKeyCifrada, empresaId!.Value, PropositoSecretoSunat.ApiKey);
        return apiKey.IsSuccess ? apiKey : Result.Failure<string>(SunatErrores.FacturacionNoDisponible, 503);
    }
}
