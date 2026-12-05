using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Sunat.Envios;

namespace SOFIA.Infrastructure.Sunat;

public static class SunatServiceCollectionExtensions
{
    private const int MaxResponseBytes = 20 * 1024 * 1024;

    // Always registered so handlers resolve, without a base URL the client answers that the integration is off
    public static IServiceCollection AddSunatBilling(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        var allowHttp = environment.IsDevelopment() || environment.IsEnvironment("Testing");

        _ = services.AddSingleton<IValidateOptions<SunatBillingOptions>>(new SunatBillingOptionsValidator(allowHttp));
        _ = services.AddOptions<SunatBillingOptions>()
            .Bind(configuration.GetSection(SunatBillingOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        _ = services.AddSingleton<ISecretosSunat, SecretosSunat>();

        _ = services.AddHttpClient<ISunatBillingClient, SunatBillingClient>((provider, client) =>
            {
                var options = provider.GetRequiredService<IOptions<SunatBillingOptions>>().Value;
                client.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
                client.MaxResponseContentBufferSize = MaxResponseBytes;
                if (options.Habilitado && options.TryGetBaseUri(out var uri))
                {
                    client.BaseAddress = uri;
                }
            })
            // A redirect would carry the API key to another address
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                UseCookies = false,
                PooledConnectionLifetime = TimeSpan.FromMinutes(5)
            })
            .RedactLoggedHeaders([SunatBillingClient.ApiKeyHeader]);

        // The builder also serves the manual retry, so both are registered even with the integration off
        _ = services.AddScoped<SunatPayloadBuilder>();
        _ = services.AddScoped<SunatEnvioProcessor>();

        // Without a base URL nothing is ever sent, so the worker is not even started
        if (!string.IsNullOrWhiteSpace(configuration.GetSection(SunatBillingOptions.SectionName)[nameof(SunatBillingOptions.BaseUrl)]))
        {
            _ = services.AddHostedService<SunatEnvioWorker>();
        }

        return services;
    }
}
