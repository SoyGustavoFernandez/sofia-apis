namespace SOFIA.IntegrationTests.Sunat;

// A new primary handler per client build, all of them answer from the same fake API
internal sealed class FakeSunatHandler(FakeSunatBillingApi api) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        api.ResponderAsync(request, cancellationToken);
}
