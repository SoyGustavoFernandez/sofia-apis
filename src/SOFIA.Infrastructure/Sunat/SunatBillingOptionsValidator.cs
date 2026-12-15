using Microsoft.Extensions.Options;

namespace SOFIA.Infrastructure.Sunat;

// Nothing is required while the integration is off, and messages never echo the configured values
public sealed class SunatBillingOptionsValidator(bool allowHttp) : IValidateOptions<SunatBillingOptions>
{
    public ValidateOptionsResult Validate(string? name, SunatBillingOptions options)
    {
        if (!options.Habilitado)
        {
            return ValidateOptionsResult.Success;
        }

        var errors = new List<string>();
        if (!options.TryGetBaseUri(out var uri) || (uri!.Scheme != Uri.UriSchemeHttps && !allowHttp))
        {
            errors.Add("CRITICAL: SunatBilling:BaseUrl must be an absolute https URL without query or credentials (http is only accepted in Development and Testing).");
        }

        if (!options.TryGetEncryptionKey(out _))
        {
            errors.Add("CRITICAL: SunatBilling:EncryptionKey must be the base64 of 32 bytes when SunatBilling:BaseUrl is set.");
        }

        if (!options.AllPreviousKeysAreValid())
        {
            errors.Add("CRITICAL: every SunatBilling:PreviousEncryptionKeys entry must be the base64 of 32 bytes.");
        }

        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}
