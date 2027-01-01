namespace SOFIA.IntegrationTests.Sunat;

// Calls to a running sunat-billing-api (and SUNAT Beta behind it) happen only when its address is given
public sealed class SunatApiRealFactAttribute : FactAttribute
{
    public const string UrlVariable = "SUNAT_BILLING_E2E_URL";
    public const string PlatformKeyVariable = "SUNAT_BILLING_E2E_PLATFORM_KEY";
    public const string SolUserVariable = "SUNAT_BILLING_E2E_SOL_USER";
    public const string SolPasswordVariable = "SUNAT_BILLING_E2E_SOL_PASSWORD";

    public SunatApiRealFactAttribute()
    {
        string[] faltan = [.. new[] { UrlVariable, PlatformKeyVariable, SolUserVariable, SolPasswordVariable }
            .Where(v => string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(v)))];
        if (faltan.Length > 0)
        {
            Skip = $"Set {string.Join(", ", faltan)} to call a running sunat-billing-api.";
        }
    }
}
