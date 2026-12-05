using SOFIA.Domain.Common;

namespace SOFIA.Domain.Entities;

// Billing credentials of one company, TenantId is the EmpresaId and both secrets are stored encrypted
public sealed class SunatTenantConfig : BaseEntity
{
    public const int SecretoMaxLength = 1000;

    private SunatTenantConfig() { }

    public bool Habilitado { get; private set; }
    public string ApiKeyCifrada { get; private set; } = string.Empty;
    public string? WebhookSecretCifrado { get; private set; }

    // Comprobantes issued before this instant are never sent
    public DateTime DesdeUtc { get; private set; }

    public static Result<SunatTenantConfig> Create(Guid empresaId, string apiKeyCifrada, string? webhookSecretCifrado, bool habilitado, DateTime desdeUtc)
    {
        if (empresaId == Guid.Empty)
        {
            return Result.Failure<SunatTenantConfig>(Error.Validation("SunatConfiguracion.Empresa.Requerida", "The company is required."));
        }

        var config = new SunatTenantConfig { TenantId = empresaId };
        var result = config.Update(apiKeyCifrada, webhookSecretCifrado, habilitado, desdeUtc);
        return result.IsSuccess ? Result.Success(config) : Result.Failure<SunatTenantConfig>(result.Error);
    }

    // A null webhook secret keeps the stored one
    public Result Update(string apiKeyCifrada, string? webhookSecretCifrado, bool habilitado, DateTime desdeUtc)
    {
        if (string.IsNullOrWhiteSpace(apiKeyCifrada) || apiKeyCifrada.Length > SecretoMaxLength)
        {
            return Result.Failure(Error.Validation("SunatConfiguracion.ApiKey.Invalida", "The encrypted API key is required."));
        }

        if (webhookSecretCifrado is not null && (string.IsNullOrWhiteSpace(webhookSecretCifrado) || webhookSecretCifrado.Length > SecretoMaxLength))
        {
            return Result.Failure(Error.Validation("SunatConfiguracion.WebhookSecret.Invalido", "The encrypted webhook secret is not valid."));
        }

        ApiKeyCifrada = apiKeyCifrada;
        WebhookSecretCifrado = webhookSecretCifrado ?? WebhookSecretCifrado;
        Habilitado = habilitado;
        DesdeUtc = desdeUtc;
        return Result.Success();
    }
}
