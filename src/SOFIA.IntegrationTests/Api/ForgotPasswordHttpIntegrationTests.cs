using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using SOFIA.IntegrationTests.Infrastructure;

namespace SOFIA.IntegrationTests.Api;

public class ForgotPasswordHttpIntegrationTests(SofiaWebAppFactory factory) : BaseIntegrationTest(factory)
{
    private HttpClient CreateClient() => Factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });

    [Theory]
    [InlineData("")]
    [InlineData("not-an-email")]
    public async Task ForgotPassword_ShouldReturnBadRequest_WhenEmailIsMalformed(string email)
    {
        var response = await CreateClient().PostAsJsonAsync("/api/v1/auth/forgot-password", new { email });

        _ = response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        _ = json.RootElement.GetProperty("code").GetString().Should().Be("ForgotPasswordCommand.Email");
    }

    [Fact]
    public async Task ForgotPassword_ShouldReturnOk_WhenEmailIsValidButUnknown()
    {
        var response = await CreateClient().PostAsJsonAsync("/api/v1/auth/forgot-password", new { email = $"nadie_{Guid.NewGuid():N}@sofia.test" });

        _ = response.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
