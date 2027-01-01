using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Infrastructure.Sunat;
using SOFIA.IntegrationTests.Infrastructure;

namespace SOFIA.IntegrationTests.Sunat;

// Real API and database with the billing integration on, the billing API is the in-memory fake and the worker is driven by each test
public class SunatWebAppFactory : SofiaWebAppFactory
{
    public const string BaseUrl = "http://sunat-billing.test/";
    public const int TimeoutSeconds = 2;

    // Generated per run, so no key is ever committed
    private readonly string _encryptionKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(SunatBillingOptions.EncryptionKeyBytes));

    internal FakeSunatBillingApi BillingApi { get; } = new();

    // Overridden by the opt-in tests that talk to a running billing API
    protected virtual string BillingBaseUrl => BaseUrl;
    protected virtual int BillingTimeoutSeconds => TimeoutSeconds;
    protected virtual bool UsaApiSimulada => true;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);

        _ = builder.UseSetting("SunatBilling:BaseUrl", BillingBaseUrl);
        _ = builder.UseSetting("SunatBilling:EncryptionKey", _encryptionKey);
        _ = builder.UseSetting("SunatBilling:TimeoutSeconds", BillingTimeoutSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture));
        _ = builder.UseSetting("SunatBilling:PollSeconds", "1");

        _ = builder.ConfigureServices(services =>
        {
            // The background loop would race with the assertions, tests run the processor or start the worker themselves
            foreach (var worker in services.Where(d => d.ServiceType == typeof(IHostedService) && d.ImplementationType == typeof(SunatEnvioWorker)).ToList())
            {
                _ = services.Remove(worker);
            }

            // Only the primary handler changes: timeout, header redaction and the typed client stay as the API registers them
            if (UsaApiSimulada)
            {
                _ = services.AddHttpClient<ISunatBillingClient, SunatBillingClient>().ConfigurePrimaryHttpMessageHandler(() => new FakeSunatHandler(BillingApi));
            }
        });
    }
}
