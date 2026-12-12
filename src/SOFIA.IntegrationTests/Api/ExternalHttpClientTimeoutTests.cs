using Microsoft.Extensions.DependencyInjection;
using SOFIA.IntegrationTests.Infrastructure;

namespace SOFIA.IntegrationTests.Api;

public class ExternalHttpClientTimeoutTests(SofiaWebAppFactory factory) : BaseIntegrationTest(factory)
{
    [Theory]
    [InlineData("IRecetaAnalyzer", 90)]
    [InlineData("IPrivacyService", 60)]
    public void ExternalClients_ShouldHaveAnExplicitTimeout(string clientName, int expectedSeconds)
    {
        using var scope = Factory.Services.CreateScope();

        var client = scope.ServiceProvider.GetRequiredService<IHttpClientFactory>().CreateClient(clientName);

        _ = client.Timeout.Should().Be(TimeSpan.FromSeconds(expectedSeconds));
    }
}
