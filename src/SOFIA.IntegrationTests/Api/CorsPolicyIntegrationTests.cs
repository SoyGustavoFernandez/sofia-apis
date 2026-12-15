using System.Net;
using SOFIA.IntegrationTests.Infrastructure;

namespace SOFIA.IntegrationTests.Api;

public class CorsPolicyIntegrationTests(SofiaWebAppFactory factory) : BaseIntegrationTest(factory)
{
    private const string AllowedOrigin = "http://localhost:4200";

    private async Task<HttpResponseMessage> PreflightAsync(string origin, string method, string headers)
    {
        var request = new HttpRequestMessage(HttpMethod.Options, "/api/v1/auth/login");
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", method);
        request.Headers.Add("Access-Control-Request-Headers", headers);
        return await Factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") }).SendAsync(request);
    }

    [Theory]
    [InlineData("POST", "authorization,content-type,x-sofia-csrf")]
    [InlineData("DELETE", "authorization")]
    public async Task Preflight_ShouldBeAccepted_ForTheMethodsAndHeadersTheSpaUses(string method, string headers)
    {
        var response = await PreflightAsync(AllowedOrigin, method, headers);

        _ = response.Headers.TryGetValues("Access-Control-Allow-Origin", out var origin).Should().BeTrue();
        _ = origin!.Single().Should().Be(AllowedOrigin);
        _ = response.Headers.GetValues("Access-Control-Allow-Credentials").Single().Should().Be("true");
    }

    [Theory]
    [InlineData("TRACE", "authorization")]
    [InlineData("POST", "x-custom-evil")]
    public async Task Preflight_ShouldBeRefused_ForOtherMethodsOrHeaders(string method, string headers)
    {
        var response = await PreflightAsync(AllowedOrigin, method, headers);

        // The browser blocks the real request unless the requested method and headers appear in the answer
        var methods = response.Headers.TryGetValues("Access-Control-Allow-Methods", out var m) ? string.Join(",", m) : "";
        var allowedHeaders = response.Headers.TryGetValues("Access-Control-Allow-Headers", out var h) ? string.Join(",", h) : "";
        var granted = methods.Split(',').Contains(method) && allowedHeaders.Split(',').Contains(headers);
        _ = granted.Should().BeFalse();
    }

    [Fact]
    public async Task Preflight_ShouldBeRefused_ForAnUnlistedOrigin()
    {
        var response = await PreflightAsync("https://evil.example", "POST", "authorization");

        _ = response.Headers.Contains("Access-Control-Allow-Origin").Should().BeFalse();
        _ = response.StatusCode.Should().BeOneOf(HttpStatusCode.NoContent, HttpStatusCode.OK, HttpStatusCode.MethodNotAllowed);
    }
}
