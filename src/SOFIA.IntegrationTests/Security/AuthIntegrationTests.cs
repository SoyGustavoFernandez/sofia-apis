using System.Net;
using System.Net.Http.Headers;
using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Security.Commands.ForgotPassword;
using SOFIA.Application.Security.Commands.Login;
using SOFIA.Application.Security.Commands.Logout;
using SOFIA.Application.Security.Commands.RefreshToken;
using SOFIA.Application.Security.Commands.Register;
using SOFIA.Application.Security.Commands.ResetPassword;
using SOFIA.IntegrationTests.Infrastructure;

namespace SOFIA.IntegrationTests.Security;

public class AuthIntegrationTests(SofiaWebAppFactory factory) : BaseIntegrationTest(factory)
{
    [Fact]
    public async Task Login_ShouldReturnJwt_WhenCredencialesCorrectas()
    {
        // Arrange — login requires a real company with an active subscription
        var (username, _) = await RegistrarEmpresaAnonimaAsync();

        var command = new LoginCommand(username, "TestPassword123!");

        // Act
        var result = await Sender.Send(command);

        // Assert
        _ = result.IsSuccess.Should().BeTrue();
        _ = result.Value.AccessToken.Should().NotBeNullOrEmpty(because: "debe devolver un JWT válido");
    }

    [Fact]
    public async Task Login_ShouldReturnUnauthorized_WhenPasswordIncorrecto()
    {
        // Arrange
        var (_, username, _) = await SeedCuentaAsync();

        var command = new LoginCommand(username, "contraseña_incorrecta");

        // Act
        var result = await Sender.Send(command);

        // Assert
        _ = result.IsFailure.Should().BeTrue();
        _ = result.StatusCode.Should().Be(401);
    }

    [Fact]
    public async Task Register_ShouldReturnConflict_WhenUsernameYaExiste()
    {
        // Arrange
        var (_, username, _) = await SeedCuentaAsync();

        // Intentar registrar otra cuenta con el mismo username (empleado diferente)
        var otroEmpleado = await SeedEmpleadoAsync();
        var command = new RegisterAccountCommand(otroEmpleado, username, "OtroPassword123!");

        // Act
        var result = await Sender.Send(command);

        // Assert
        _ = result.IsFailure.Should().BeTrue();
        _ = result.StatusCode.Should().Be(409, because: "username duplicado debe retornar Conflict");
    }

    [Fact]
    public async Task Logout_ShouldRevokeRefreshToken_WhenIssuedDuringAnonymousSignUp()
    {
        // Arrange — sign-up runs anonymously, so its refresh token is stored without tenant
        CurrentUser.Empresa = null;
        var usuario = $"logout_{Guid.NewGuid():N}"[..20];
        var registro = await Sender.Send(RegistroEmpresaBuilder.Nuevo(usuario));
        _ = registro.IsSuccess.Should().BeTrue();

        var cuenta = await DbContext.Cuentas
            .IgnoreQueryFilters()
            .AsNoTracking()
            .SingleAsync(c => c.NombreUsuario == usuario);

        // Act — logout runs authenticated, inside the company's tenant
        CurrentUser.Empresa = cuenta.TenantId;
        var logout = await Sender.Send(new LogoutCommand(cuenta.Id));

        CurrentUser.Empresa = null;
        var refresh = await Sender.Send(new RefreshTokenCommand(registro.Value!.RefreshToken));

        // Assert
        _ = logout.IsSuccess.Should().BeTrue();
        _ = refresh.IsFailure.Should().BeTrue(because: "a refresh token must stop working after logout");
        _ = refresh.StatusCode.Should().Be(401);
    }

    [Fact]
    public async Task Logout_ShouldRevokeRefreshToken_WhenAccessTokenExpiredAndOnlyCookieIsPresent()
    {
        // Arrange — an expired bearer leaves the request anonymous, with no tenant and no account id
        var (_, refreshToken) = await RegistrarEmpresaAnonimaAsync();

        // Act
        var logout = await Sender.Send(new LogoutCommand(RefreshToken: refreshToken));
        var refresh = await Sender.Send(new RefreshTokenCommand(refreshToken));

        // Assert
        _ = logout.IsSuccess.Should().BeTrue();
        _ = refresh.IsFailure.Should().BeTrue(because: "the refresh cookie alone must end the session");
        _ = refresh.StatusCode.Should().Be(401);
    }

    [Fact]
    public async Task ResetPassword_ShouldRevokeRefreshToken_WhenIssuedDuringAnonymousSignUp()
    {
        // Arrange — the whole recovery flow is anonymous, like sign-up
        var (usuario, refreshToken) = await RegistrarEmpresaAnonimaAsync();
        var (recoveryToken, _) = await SolicitarRecuperacionAsync(usuario);

        // Act
        var reset = await Sender.Send(new ResetPasswordCommand(usuario, recoveryToken, "NuevaClave123!"));
        var refresh = await Sender.Send(new RefreshTokenCommand(refreshToken));

        // Assert
        _ = reset.IsSuccess.Should().BeTrue();
        _ = refresh.IsFailure.Should().BeTrue(because: "a refresh token must stop working after a password reset");
        _ = refresh.StatusCode.Should().Be(401);
    }

    [Fact]
    public async Task Refresh_ShouldRevokeCurrentSession_WhenRotatedTokenIsReplayed()
    {
        // Arrange — rotate once, then age the rotated token past the concurrent-refresh grace period
        var (_, tokenRobado) = await RegistrarEmpresaAnonimaAsync();
        var rotacion = await Sender.Send(new RefreshTokenCommand(tokenRobado));
        _ = rotacion.IsSuccess.Should().BeTrue();

        var hashRobado = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(tokenRobado)));
        _ = await DbContext.RefreshTokens
            .IgnoreQueryFilters()
            .Where(rt => rt.TokenHash == hashRobado)
            .ExecuteUpdateAsync(s => s.SetProperty(rt => rt.RevokedAt, DateTimeOffset.UtcNow.AddMinutes(-5)));
        // The handlers share this DbContext, so the tracked token would hide the aged RevokedAt
        DbContext.ChangeTracker.Clear();

        // Act
        var replay = await Sender.Send(new RefreshTokenCommand(tokenRobado));
        var sesionLegitima = await Sender.Send(new RefreshTokenCommand(rotacion.Value!.RefreshToken));

        // Assert
        _ = replay.StatusCode.Should().Be(401);
        _ = sesionLegitima.IsFailure.Should().BeTrue(because: "replaying a rotated token must end every session of the account");
        _ = sesionLegitima.StatusCode.Should().Be(401);
    }

    [Fact]
    public async Task SuspendedCompany_ShouldBlockLoginRefreshAndLiveAccessTokens()
    {
        // Arrange — the company is suspended after its session was issued
        var (usuario, refreshToken, accessToken) = await RegistrarEmpresaAnonimaConTokensAsync();
        var cuenta = await DbContext.Cuentas.IgnoreQueryFilters().AsNoTracking().SingleAsync(c => c.NombreUsuario == usuario);
        var empresa = await DbContext.Empresas.IgnoreQueryFilters().SingleAsync(e => e.Id == cuenta.TenantId);
        empresa.Suspender();
        _ = await DbContext.SaveChangesAsync();

        var client = Factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        // Act
        var login = await Sender.Send(new LoginCommand(usuario, "TestPassword123!"));
        var refresh = await Sender.Send(new RefreshTokenCommand(refreshToken));
        var request = await client.GetAsync("/api/v1/auth/me");

        // Assert
        _ = login.StatusCode.Should().Be(403);
        _ = login.Error.Code.Should().Be("Auth.EmpresaNoVigente");
        _ = refresh.StatusCode.Should().Be(401);
        _ = request.StatusCode.Should().Be(HttpStatusCode.Unauthorized, because: "an access token of a suspended company must stop working");
    }

    [Fact]
    public async Task ActiveCompany_ShouldAcceptLiveAccessToken()
    {
        var (_, _, accessToken) = await RegistrarEmpresaAnonimaConTokensAsync();
        var client = Factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        var request = await client.GetAsync("/api/v1/auth/me");

        _ = request.StatusCode.Should().NotBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ForcedPasswordChange_ShouldOnlyAllowChangePasswordUntilDone()
    {
        // Arrange — an admin forces the change while the user already holds a live access token
        var (usuario, _, liveAccessToken) = await RegistrarEmpresaAnonimaConTokensAsync();
        _ = await DbContext.Cuentas
            .IgnoreQueryFilters()
            .Where(c => c.NombreUsuario == usuario)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.RequiereCambioClave, true));
        DbContext.ChangeTracker.Clear();

        var liveClient = CreateClient(liveAccessToken);
        var liveRequest = await liveClient.GetAsync("/api/v1/laboratorios/plantilla");

        var (flaggedToken, flaggedLogin) = await LoginAsync(usuario, "TestPassword123!");
        var client = CreateClient(flaggedToken);

        // Act
        var blocked = await client.GetAsync("/api/v1/laboratorios/plantilla");
        var profile = await client.GetAsync("/api/v1/auth/me");
        var change = await client.PostAsJsonAsync("/api/v1/auth/change-password", new { currentPassword = "TestPassword123!", newPassword = "NuevaClave123!" });
        _ = change.StatusCode.Should().Be(HttpStatusCode.NoContent, await change.Content.ReadAsStringAsync());
        var oldTokenAfterChange = await client.GetAsync("/api/v1/auth/me");

        var (newToken, newLogin) = await LoginAsync(usuario, "NuevaClave123!");
        var unblocked = await CreateClient(newToken).GetAsync("/api/v1/laboratorios/plantilla");

        // Assert
        _ = liveRequest.StatusCode.Should().Be(HttpStatusCode.Forbidden, because: "the database flag also applies to tokens issued before it was set");
        _ = flaggedLogin.GetProperty("requiereCambioClave").GetBoolean().Should().BeTrue();
        _ = blocked.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        using (var body = JsonDocument.Parse(await blocked.Content.ReadAsStringAsync()))
        {
            _ = body.RootElement.GetProperty("code").GetString().Should().Be("Auth.CambioClaveRequerido");
        }

        _ = profile.StatusCode.Should().NotBe(HttpStatusCode.Forbidden, because: "the profile stays reachable during a forced change");
        _ = profile.StatusCode.Should().NotBe(HttpStatusCode.Unauthorized);
        _ = oldTokenAfterChange.StatusCode.Should().Be(HttpStatusCode.Unauthorized, because: "changing the password ends every session");
        _ = newLogin.GetProperty("requiereCambioClave").GetBoolean().Should().BeFalse();
        _ = unblocked.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task PasswordRecovery_ShouldEmailAFragmentLinkWhoseTokenResetsThePassword_AndTheNewPasswordLogsIn()
    {
        // Arrange
        var (usuario, _) = await RegistrarEmpresaAnonimaAsync();

        // Act — forgot → emailed link → reset → login, exactly as the SPA does it
        var (token, link) = await SolicitarRecuperacionAsync(usuario);
        var reset = await Sender.Send(new ResetPasswordCommand(usuario, token, "NuevaClave123!"));
        var loginNueva = await Sender.Send(new LoginCommand(usuario, "NuevaClave123!"));
        var loginVieja = await Sender.Send(new LoginCommand(usuario, "TestPassword123!"));
        var reuso = await Sender.Send(new ResetPasswordCommand(usuario, token, "OtraClave123!"));

        // Assert
        _ = link.Should().StartWith($"{SofiaWebAppFactory.FrontendBaseUrl}/auth/reset-password#token=");
        _ = new Uri(link).Query.Should().BeEmpty(because: "the token travels only in the fragment");
        _ = reset.IsSuccess.Should().BeTrue();
        _ = loginNueva.IsSuccess.Should().BeTrue();
        _ = loginVieja.IsFailure.Should().BeTrue();
        _ = reuso.Error.Code.Should().Be("Auth.InvalidToken", because: "a recovery token works only once");
    }

    [Fact]
    public async Task PasswordRecovery_ShouldResetThePasswordOfAnExpiredCompany_WhileLoginStaysBlocked()
    {
        var (usuario, _) = await RegistrarEmpresaAnonimaAsync();
        var cuenta = await DbContext.Cuentas.IgnoreQueryFilters().AsNoTracking().SingleAsync(c => c.NombreUsuario == usuario);
        _ = await DbContext.Database.ExecuteSqlAsync($"UPDATE Empresas SET FechaVencimiento = {DateTimeOffset.UtcNow.AddDays(-1)} WHERE Empresa_ID = {cuenta.TenantId}");
        DbContext.ChangeTracker.Clear();

        var (token, _) = await SolicitarRecuperacionAsync(usuario);
        var reset = await Sender.Send(new ResetPasswordCommand(usuario, token, "NuevaClave123!"));
        var login = await Sender.Send(new LoginCommand(usuario, "NuevaClave123!"));

        _ = reset.IsSuccess.Should().BeTrue();
        _ = login.Error.Code.Should().Be("Auth.EmpresaNoVigente", because: "a new password does not reactivate the subscription");
    }

    [Fact]
    public async Task ForgotPassword_ShouldSendNothing_WhenTheEmployeeHasNoEmail()
    {
        var (usuario, _) = await RegistrarEmpresaAnonimaAsync();
        var empleadoId = await DbContext.Cuentas.IgnoreQueryFilters().Where(c => c.NombreUsuario == usuario).Select(c => c.EmpleadoId).SingleAsync();
        _ = await DbContext.Empleados.IgnoreQueryFilters().Where(e => e.Id == empleadoId).ExecuteUpdateAsync(s => s.SetProperty(e => e.Email, (string?)null));
        DbContext.ChangeTracker.Clear();
        var antes = Factory.EmailSender.Messages.Count;

        var result = await Sender.Send(new SendPasswordRecoveryCommand($"{usuario}@sofia.test"));

        _ = result.IsSuccess.Should().BeTrue();
        _ = Factory.EmailSender.Messages.Count.Should().Be(antes);
        var cuenta = await DbContext.Cuentas.IgnoreQueryFilters().AsNoTracking().SingleAsync(c => c.NombreUsuario == usuario);
        _ = cuenta.RecoveryToken.Should().BeNull();
    }

    [Fact]
    public async Task ForgotPassword_ShouldEmailTheAdmin_WhenRegisteredThroughSignUp()
    {
        var (usuario, _) = await RegistrarEmpresaAnonimaAsync();

        var result = await Sender.Send(new SendPasswordRecoveryCommand($"{usuario}@sofia.test"));

        _ = result.IsSuccess.Should().BeTrue();
        _ = Factory.EmailSender.Messages.Should().ContainSingle(m => m.To == $"{usuario}@sofia.test");
    }

    [Fact]
    public async Task ForgotPassword_ShouldAnswerAtOnceAndEmailThroughTheBackgroundWorker_WhenCalledOverHttp()
    {
        var (usuario, _) = await RegistrarEmpresaAnonimaAsync();
        var email = $"{usuario}@sofia.test";

        var response = await Factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") }).PostAsJsonAsync("/api/v1/auth/forgot-password", new { email });

        _ = response.StatusCode.Should().Be(HttpStatusCode.OK);
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (!Factory.EmailSender.Messages.Any(m => m.To == email) && DateTime.UtcNow < deadline)
        {
            await Task.Delay(200);
        }

        _ = Factory.EmailSender.Messages.Should().ContainSingle(m => m.To == email);
    }

    [Fact]
    public async Task Refresh_ShouldKeepTheCompanyNameInTheNewAccessToken()
    {
        var (usuario, refreshToken) = await RegistrarEmpresaAnonimaAsync();
        // The handlers share this DbContext, so tracked entities would fill the navigations without the Include under test
        DbContext.ChangeTracker.Clear();

        var refresh = await Sender.Send(new RefreshTokenCommand(refreshToken));

        _ = refresh.IsSuccess.Should().BeTrue();
        var claims = new JwtSecurityTokenHandler().ReadJwtToken(refresh.Value!.AccessToken).Claims.ToList();
        _ = claims.Should().ContainSingle(c => c.Type == "nombreEmpresa").Which.Value.Should().Be($"Farmacia {usuario}");
        _ = claims.Should().ContainSingle(c => c.Type == "fullName").Which.Value.Should().Be("Admin Prueba");
    }

    // ─── Helpers ────────────────────────────────────────────────────────────

    // Gives the account's employee a unique email, requests a recovery and returns the token read from the captured email link
    private async Task<(string token, string link)> SolicitarRecuperacionAsync(string usuario)
    {
        var email = $"qa.{Guid.NewGuid():N}@sofia.test";
        var empleadoId = await DbContext.Cuentas.IgnoreQueryFilters().Where(c => c.NombreUsuario == usuario).Select(c => c.EmpleadoId).SingleAsync();
        _ = await DbContext.Empleados.IgnoreQueryFilters().Where(e => e.Id == empleadoId).ExecuteUpdateAsync(s => s.SetProperty(e => e.Email, email));
        DbContext.ChangeTracker.Clear();

        var forgot = await Sender.Send(new SendPasswordRecoveryCommand(email));
        _ = forgot.IsSuccess.Should().BeTrue();

        var message = Factory.EmailSender.Messages.Should().ContainSingle(m => m.To == email).Subject;
        var link = message.TextBody.Split('\n').Select(l => l.Trim()).Single(l => l.StartsWith(SofiaWebAppFactory.FrontendBaseUrl, StringComparison.Ordinal));
        var fragment = System.Web.HttpUtility.ParseQueryString(new Uri(link).Fragment.TrimStart('#'));
        _ = fragment["usuario"].Should().Be(usuario);
        return (fragment["token"]!, link);
    }

    private HttpClient CreateClient(string accessToken)
    {
        var client = Factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }

    private async Task<(string accessToken, JsonElement body)> LoginAsync(string usuario, string password)
    {
        var client = Factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { nombreUsuario = usuario, password });
        _ = response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();
        return (body.GetProperty("accessToken").GetString()!, body);
    }

    private async Task<(string usuario, string refreshToken, string accessToken)> RegistrarEmpresaAnonimaConTokensAsync()
    {
        CurrentUser.Empresa = null;
        var usuario = $"reuse_{Guid.NewGuid():N}"[..20];
        var registro = await Sender.Send(RegistroEmpresaBuilder.Nuevo(usuario));
        _ = registro.IsSuccess.Should().BeTrue();

        return (usuario, registro.Value!.RefreshToken, registro.Value.AccessToken);
    }

    private async Task<(string usuario, string refreshToken)> RegistrarEmpresaAnonimaAsync()
    {
        var (usuario, refreshToken, _) = await RegistrarEmpresaAnonimaConTokensAsync();
        return (usuario, refreshToken);
    }

    private async Task<(Guid empleadoId, string username, string password)> SeedCuentaAsync()
    {
        var empleadoId = await SeedEmpleadoAsync();
        var username = $"user_{Guid.NewGuid():N}"[..20];
        const string password = "TestPassword123!";

        var command = new RegisterAccountCommand(empleadoId, username, password);
        var result = await Sender.Send(command);
        _ = result.IsSuccess.Should().BeTrue(because: "el seeding de cuenta no debe fallar");

        return (empleadoId, username, password);
    }

    private async Task<Guid> SeedEmpleadoAsync()
    {
        var sucursalId = await SeedSucursalAsync();

        var empleado = Domain.Entities.Empleado.Create(
            sucursalBaseId: sucursalId,
            nombres: $"Test{Guid.NewGuid():N}"[..10],
            apellidoPaterno: "ApellidoTest",
            apellidoMaterno: "MatTest").Value!;

        _ = DbContext.Empleados.Add(empleado);
        _ = await DbContext.SaveChangesAsync();
        return empleado.Id;
    }

    private async Task<Guid> SeedSucursalAsync()
    {
        var sucursal = Domain.Entities.Sucursal.Create(
            nombre: $"Suc{Guid.NewGuid():N}"[..20],
            direccionFisica: "Av. Test 123",
            numeroLicencia: $"LIC{Guid.NewGuid():N}"[..10]).Value!;

        _ = DbContext.Sucursales.Add(sucursal);
        _ = await DbContext.SaveChangesAsync();
        return sucursal.Id;
    }
}
