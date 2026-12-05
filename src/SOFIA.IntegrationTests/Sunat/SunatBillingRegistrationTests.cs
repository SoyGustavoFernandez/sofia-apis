using System.Net;
using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Sunat.Contracts;
using SOFIA.Infrastructure.Sunat;

namespace SOFIA.IntegrationTests.Sunat;

public class SunatBillingRegistrationTests
{
    private static string NewKey(int bytes = 32) => Convert.ToBase64String(RandomNumberGenerator.GetBytes(bytes));

    private static IHost BuildHost(
        string environment, Dictionary<string, string?> settings, ILoggerProvider? logs = null, RecordingSunatHandler? handler = null)
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = environment });
        _ = builder.Configuration.AddInMemoryCollection(settings);
        _ = builder.Services.AddSunatBilling(builder.Configuration, builder.Environment);
        if (logs is not null)
        {
            _ = builder.Logging.SetMinimumLevel(LogLevel.Trace).AddProvider(logs);
        }

        if (handler is not null)
        {
            _ = builder.Services.AddHttpClient<ISunatBillingClient, SunatBillingClient>().ConfigurePrimaryHttpMessageHandler(() => handler);
        }

        return builder.Build();
    }

    private static Dictionary<string, string?> Settings(string? baseUrl, string? key, string? timeout = null, string? poll = null)
    {
        var settings = new Dictionary<string, string?> { ["SunatBilling:BaseUrl"] = baseUrl, ["SunatBilling:EncryptionKey"] = key };
        if (timeout is not null)
        {
            settings["SunatBilling:TimeoutSeconds"] = timeout;
        }

        if (poll is not null)
        {
            settings["SunatBilling:PollSeconds"] = poll;
        }

        return settings;
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task Start_WithoutBaseUrl_StartsWithTheIntegrationOff(string? baseUrl)
    {
        using var host = BuildHost("Production", Settings(baseUrl, null));

        await host.StartAsync();

        _ = host.Services.GetRequiredService<ISunatBillingClient>().Habilitado.Should().BeFalse();
        var options = host.Services.GetRequiredService<IOptions<SunatBillingOptions>>().Value;
        _ = options.TimeoutSeconds.Should().Be(90);
        _ = options.PollSeconds.Should().Be(10);
        await host.StopAsync();
    }

    [Theory]
    [InlineData("Production", "https://billing.test")]
    [InlineData("Development", "http://localhost:5080")]
    [InlineData("Testing", "http://localhost:5080")]
    public async Task Start_ValidSettings_EnablesTheClient(string environment, string baseUrl)
    {
        using var host = BuildHost(environment, Settings(baseUrl, NewKey()));

        await host.StartAsync();

        _ = host.Services.GetRequiredService<ISunatBillingClient>().Habilitado.Should().BeTrue();
        await host.StopAsync();
    }

    public static TheoryData<string, string, string?, string?, string?> InvalidSettings() => new()
    {
        { "Production", "http://billing.test", NewKey(), null, null },
        { "Production", "billing.test", NewKey(), null, null },
        { "Production", "ftp://billing.test", NewKey(), null, null },
        { "Production", "https://someone@billing.test", NewKey(), null, null },
        { "Production", "https://billing.test?x=1", NewKey(), null, null },
        { "Production", "https://billing.test", null, null, null },
        { "Production", "https://billing.test", "not base64", null, null },
        { "Production", "https://billing.test", NewKey(16), null, null },
        { "Production", "https://billing.test", NewKey(33), null, null },
        { "Production", "https://billing.test", NewKey(64), null, null },
        { "Development", "http://localhost:5080", null, null, null },
        { "Production", "https://billing.test", NewKey(), "0", null },
        { "Production", "https://billing.test", NewKey(), null, "0" },
    };

    [Theory]
    [MemberData(nameof(InvalidSettings))]
    public async Task Start_InvalidSettings_FailsAtStartup(string environment, string baseUrl, string? key, string? timeout, string? poll)
    {
        using var host = BuildHost(environment, Settings(baseUrl, key, timeout, poll));

        var start = () => host.StartAsync();

        var failure = await start.Should().ThrowAsync<OptionsValidationException>();
        if (key is not null)
        {
            _ = failure.Which.Message.Should().NotContain(key);
        }
    }

    [Fact]
    public async Task EmitirAsync_WithTraceLogging_NeverLogsTheApiKeyNorTheBodies()
    {
        var apiKey = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        var requestMarker = Guid.NewGuid().ToString("N");
        var responseMarker = Guid.NewGuid().ToString("N");
        var logs = new CapturingLoggerProvider();
        var handler = new RecordingSunatHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent($$"""{"code":"Request.Validation","detail":"{{responseMarker}}"}""")
        }));
        using var host = BuildHost("Production", Settings("https://billing.test", NewKey()), logs, handler);

        var response = await host.Services.GetRequiredService<ISunatBillingClient>()
            .EmitirAsync(SunatRutas.Invoices, $$"""{"externalId":"{{requestMarker}}"}""", apiKey, CancellationToken.None);

        _ = response.Status.Should().Be(400);
        _ = handler.Requests.Single().ApiKey.Should().Be(apiKey);
        var all = string.Join('\n', logs.Entries);
        _ = all.Should().Contain("X-Api-Key", "the header log must be active for this test to prove anything");
        _ = all.Should().NotContain(apiKey).And.NotContain(requestMarker).And.NotContain(responseMarker);
    }
}
