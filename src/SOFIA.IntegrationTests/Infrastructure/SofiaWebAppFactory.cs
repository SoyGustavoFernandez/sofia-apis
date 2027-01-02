using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Infrastructure.Persistence;
using Testcontainers.MsSql;

namespace SOFIA.IntegrationTests.Infrastructure;

/// <summary>
/// WebApplicationFactory que levanta un SQL Server real en Docker (Testcontainers).
/// Requiere Docker Desktop corriendo.
/// Password leído desde user-secrets (desarrollo) o variable de entorno SOFIA_TEST_DB_PASSWORD (CI/CD).
/// Configurar con: dotnet user-secrets set "Testing:ContainerDbPassword" "TuPassword123!" --project src/SOFIA.IntegrationTests
/// </summary>
public class SofiaWebAppFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private static readonly string _testDbPassword = ResolveTestDbPassword();

    private readonly MsSqlContainer _dbContainer = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest")
        .WithPassword(_testDbPassword)
        .Build();

    public string ConnectionString => _dbContainer.GetConnectionString();

    public TestCurrentUser CurrentUser { get; } = new();

    public CapturingEmailSender EmailSender { get; } = new();

    public const string FrontendBaseUrl = "https://app.sofia.test";

    private static string ResolveTestDbPassword()
    {
        // 1. Env var (CI/CD)
        var fromEnv = Environment.GetEnvironmentVariable("SOFIA_TEST_DB_PASSWORD");
        if (!string.IsNullOrEmpty(fromEnv))
        {
            return fromEnv;
        }

        // 2. User-secrets (desarrollo local)
        var config = new ConfigurationBuilder()
            .AddUserSecrets<SofiaWebAppFactory>()
            .Build();

        var fromSecrets = config["Testing:ContainerDbPassword"];
        return !string.IsNullOrEmpty(fromSecrets)
            ? fromSecrets
            : throw new InvalidOperationException(
            "No se encontró la contraseña para el contenedor de tests. " +
            "Configúrala con: dotnet user-secrets set \"Testing:ContainerDbPassword\" \"TuPassword123!\" --project src/SOFIA.IntegrationTests");
    }

    public async Task InitializeAsync() => await _dbContainer.StartAsync();

    public new async Task DisposeAsync() => await _dbContainer.DisposeAsync();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        _ = builder.UseEnvironment("Development");

        // Local user-secrets may point Email at a real SMTP server; tests never send mail
        _ = builder.UseSetting("Email:Provider", "None");
        _ = builder.UseSetting("App:FrontendBaseUrl", FrontendBaseUrl);
        // Off by default; the tests cover the feature as it works once it is turned on
        _ = builder.UseSetting("LecturaRecetas:Habilitada", "true");

        _ = builder.ConfigureServices(services =>
        {
            // Reemplaza el DbContext registrado con uno apuntando al contenedor de test
            var descriptor = services.SingleOrDefault(d => d.ServiceType == typeof(DbContextOptions<ApplicationDbContext>));
            if (descriptor is not null)
            {
                _ = services.Remove(descriptor);
            }

            _ = services.AddDbContext<ApplicationDbContext>(options =>
                options.UseSqlServer(_dbContainer.GetConnectionString()));

            // Tests have no HttpContext, so the tenant comes from a controllable fake user
            _ = services.RemoveAll<ICurrentUser>();
            _ = services.AddSingleton(CurrentUser);
            _ = services.AddSingleton<ICurrentUser>(CurrentUser);

            _ = services.RemoveAll<IEmailSender>();
            _ = services.AddSingleton<IEmailSender>(EmailSender);

            // Ejecuta las migraciones/schema contra la BD de test
            using var scope = services.BuildServiceProvider().CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            _ = db.Database.EnsureCreated();
        });
    }

    /// <summary>Crea un scope para acceder a servicios dentro de los tests.</summary>
    public IServiceScope CreateTestScope() => Services.CreateScope();
}
