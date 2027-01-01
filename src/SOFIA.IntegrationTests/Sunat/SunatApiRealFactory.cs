namespace SOFIA.IntegrationTests.Sunat;

// SOFIA with its real HTTP client pointed at a running sunat-billing-api
public sealed class SunatApiRealFactory : SunatWebAppFactory
{
    protected override string BillingBaseUrl => Environment.GetEnvironmentVariable(SunatApiRealFactAttribute.UrlVariable) ?? BaseUrl;
    protected override int BillingTimeoutSeconds => 90;
    protected override bool UsaApiSimulada => false;
}
