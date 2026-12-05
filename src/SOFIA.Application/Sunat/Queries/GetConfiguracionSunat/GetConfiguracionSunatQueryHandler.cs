using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Application.Security;
using SOFIA.Domain.Common;

namespace SOFIA.Application.Sunat.Queries.GetConfiguracionSunat;

public class GetConfiguracionSunatQueryHandler(IApplicationDbContext context, ICurrentUser currentUser, ISunatBillingClient client)
    : IRequestHandler<GetConfiguracionSunatQuery, Result<ConfiguracionSunatDto>>
{
    public async Task<Result<ConfiguracionSunatDto>> Handle(GetConfiguracionSunatQuery request, CancellationToken cancellationToken)
    {
        // Checked here too because this handler reaches outside the caller's tenant
        if (!currentUser.EsAdminPlataforma)
        {
            return Result.Failure<ConfiguracionSunatDto>(PlataformaAdminPolicy.RequiredError, 403);
        }

        var existe = await context.Empresas.IgnoreQueryFilters([QueryFilters.Tenant]).AnyAsync(e => e.Id == request.EmpresaId, cancellationToken);
        if (!existe)
        {
            return Result.Failure<ConfiguracionSunatDto>(Error.NotFound("Empresa.NotFound", "The company does not exist."), 404);
        }

        // Projected to flags, so no secret is ever loaded into memory
        var config = await context.SUNATConfiguraciones
            .IgnoreQueryFilters([QueryFilters.Tenant])
            .AsNoTracking()
            .Where(c => c.TenantId == request.EmpresaId)
            .Select(c => new { c.Habilitado, c.DesdeUtc, TieneApiKey = c.ApiKeyCifrada != "", TieneWebhookSecret = c.WebhookSecretCifrado != null })
            .FirstOrDefaultAsync(cancellationToken);

        return Result.Success(new ConfiguracionSunatDto(
            request.EmpresaId,
            config is not null,
            config?.Habilitado ?? false,
            config?.DesdeUtc,
            config?.TieneApiKey ?? false,
            config?.TieneWebhookSecret ?? false,
            client.Habilitado,
            $"/api/v1/webhooks/sunat/{request.EmpresaId}"));
    }
}
