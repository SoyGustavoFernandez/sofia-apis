using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Azure.Communication.Email;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;
using SOFIA.Application.Common.Excel;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Application.Security;
using SOFIA.Infrastructure.Authentication;
using SOFIA.Infrastructure.Email;
using SOFIA.Infrastructure.Excel;
using SOFIA.Infrastructure.Persistence;
using SOFIA.Infrastructure.Services;
using SOFIA.Infrastructure.Sunat;

namespace SOFIA.Infrastructure;

public static class DependencyInjection
{
    private static readonly TimeSpan EmpresaVigenciaCacheTtl = TimeSpan.FromMinutes(1);

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        _ = services.AddDbContext<ApplicationDbContext>(options =>
        {
            _ = options.UseSqlServer(configuration.GetConnectionString("DefaultConnection"));
            _ = options.ConfigureWarnings(w => w
                .Ignore(Microsoft.EntityFrameworkCore.Diagnostics.CoreEventId.PossibleIncorrectRequiredNavigationWithQueryFilterInteractionWarning)
                // Failed saves carry SQL messages with key values (e.g. DNIs); GlobalExceptionHandler logs them sanitized instead
                .Log(
                    (Microsoft.EntityFrameworkCore.Diagnostics.CoreEventId.SaveChangesFailed, Microsoft.Extensions.Logging.LogLevel.Debug),
                    (Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.CommandError, Microsoft.Extensions.Logging.LogLevel.Debug)));
        });

        _ = services.AddScoped<IApplicationDbContext>(provider => provider.GetRequiredService<ApplicationDbContext>());

        // Excel
        _ = services.AddScoped<IExcelReaderService, ExcelReaderService>();
        _ = services.AddSingleton<IOrdenCompraPdfGenerator, Pdf.OrdenCompraPdfGenerator>();

        // Sanitization
        _ = services.AddSingleton<ISanitizer, HtmlSanitizerService>();

        // Authentication
        _ = services.AddScoped<IPasswordHasher, PasswordHasher>();
        _ = services.AddScoped<IJwtProvider, JwtProvider>();
        _ = services.Configure<JwtOptions>(configuration.GetSection("Jwt"));

        var jwtOptions = configuration.GetSection("Jwt").Get<JwtOptions>()
            ?? throw new InvalidOperationException("JWT configuration is missing.");

        jwtOptions.EnsureValid();

        _ = services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    ValidIssuer = jwtOptions.Issuer,
                    ValidAudience = jwtOptions.Audience,
                    IssuerSigningKeys = jwtOptions.ValidationKeys(),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    ClockSkew = TimeSpan.FromSeconds(30),
                };

                options.Events = new JwtBearerEvents
                {
                    OnTokenValidated = async context =>
                    {
                        var dbContext = context.HttpContext.RequestServices.GetRequiredService<IApplicationDbContext>();

                        var userIdClaim = context.Principal?.FindFirstValue(JwtRegisteredClaimNames.Sub)
                                         ?? context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);

                        var securityStampClaim = context.Principal?.FindFirstValue("securityStamp");

                        if (string.IsNullOrEmpty(userIdClaim) ||
                            string.IsNullOrEmpty(securityStampClaim) ||
                            !Guid.TryParse(userIdClaim, out var userId) ||
                            !Guid.TryParse(securityStampClaim, out var securityStamp))
                        {
                            context.Fail("Unauthorized: Missing or invalid security claims.");
                            return;
                        }

                        // HttpContext.User is not populated yet at this point, so the tenant filter cannot apply
                        var cuenta = await dbContext.Cuentas
                            .IgnoreQueryFilters([QueryFilters.Tenant])
                            .Where(c => c.Id == userId &&
                                        c.SecurityStamp == securityStamp &&
                                        c.CuentaActiva &&
                                        !c.IsDeleted)
                            .Select(c => new { c.RequiereCambioClave, c.EsAdminPlataforma })
                            .FirstOrDefaultAsync();

                        if (cuenta is null)
                        {
                            context.Fail("Unauthorized: Security stamp is invalid or account is inactive.");
                            return;
                        }

                        SyncFlagClaim(context.Principal, PasswordChangePolicy.ClaimType, cuenta.RequiereCambioClave);
                        SyncFlagClaim(context.Principal, PlataformaAdminPolicy.ClaimType, cuenta.EsAdminPlataforma);

                        if (!Guid.TryParse(context.Principal?.FindFirstValue("empresaId"), out var empresaId))
                        {
                            context.Fail("Unauthorized: Missing or invalid company claim.");
                            return;
                        }

                        // Same exemption as login: the platform operator keeps working whatever the state of its own company
                        if (cuenta.EsAdminPlataforma)
                        {
                            return;
                        }

                        // Cached per company so suspending or expiring it cuts live access tokens within this TTL
                        var cache = context.HttpContext.RequestServices.GetRequiredService<IMemoryCache>();
                        var empresaVigente = await cache.GetOrCreateAsync($"empresa-vigente:{empresaId}", entry =>
                        {
                            entry.AbsoluteExpirationRelativeToNow = EmpresaVigenciaCacheTtl;
                            return dbContext.EmpresaEstaVigenteAsync(empresaId, context.HttpContext.RequestAborted);
                        });

                        if (!empresaVigente)
                        {
                            context.Fail("Unauthorized: The company's subscription is not active.");
                        }
                    }
                };
            });

        _ = services.AddMemoryCache();
        _ = services.AddSingleton<IPermissionCache, MemoryPermissionCache>();
        _ = services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
        _ = services.AddScoped<IAuthorizationHandler, PermissionAuthorizationHandler>();
        _ = services.AddHostedService<OutboxProcessor>();
        _ = services.AddSingleton<PasswordRecoveryQueue>();
        _ = services.AddSingleton<IPasswordRecoveryQueue>(sp => sp.GetRequiredService<PasswordRecoveryQueue>());
        _ = services.AddHostedService<PasswordRecoveryWorker>();

        // AI and Privacy Services
        _ = services.AddHttpClient<IPrivacyService, PresidioPrivacyService>(client => ConfigurePresidioClient(client, configuration));
        // A slow model call must not hold the user's request for the framework default of 100 seconds
        _ = services.Configure<LecturaRecetasOptions>(configuration.GetSection(LecturaRecetasOptions.SectionName));
        _ = services.AddSingleton<ILecturaRecetasSettings, LecturaRecetasSettings>();
        _ = services.AddHttpClient<IRecetaAnalyzer, GeminiRecetaAnalyzer>(client => client.Timeout = TimeSpan.FromSeconds(90));
        _ = services.AddScoped<IBuscadorService, BuscadorFuzzyService>();

        AddEmail(services, configuration, environment);
        _ = services.AddSunatBilling(configuration, environment);

        // Deny by default: endpoints without auth metadata require an authenticated user
        _ = services.AddAuthorization(options =>
        {
            options.FallbackPolicy = new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .Build();

            // A claim, not a permission: the Admin role bypass of PermissionAuthorizationHandler must not reach it
            options.AddPolicy(PlataformaAdminPolicy.Name, policy => policy
                .RequireAuthenticatedUser()
                .RequireClaim(PlataformaAdminPolicy.ClaimType, "true"));
        });

        return services;
    }

    // Fails fast on incomplete settings; only Development/Testing may run without a provider (recovery emails are then discarded)
    private static void AddEmail(IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        var isDevelopment = environment.IsDevelopment() || environment.IsEnvironment("Testing");
        var emailOptions = configuration.GetSection(EmailOptions.SectionName).Get<EmailOptions>() ?? new EmailOptions();
        emailOptions.EnsureValid(allowDisabled: isDevelopment);

        var appOptions = configuration.GetSection(AppOptions.SectionName).Get<AppOptions>() ?? new AppOptions();
        if (!emailOptions.IsDisabled || !isDevelopment)
        {
            appOptions.EnsureValid(allowHttp: isDevelopment);
        }

        _ = services.Configure<EmailOptions>(configuration.GetSection(EmailOptions.SectionName));
        _ = services.Configure<AppOptions>(configuration.GetSection(AppOptions.SectionName));
        _ = services.AddSingleton<IFrontendLinks, FrontendLinks>();
        (configuration.GetSection(NotificationOptions.SectionName).Get<NotificationOptions>() ?? new NotificationOptions()).EnsureValid();
        _ = services.Configure<NotificationOptions>(configuration.GetSection(NotificationOptions.SectionName));
        _ = services.AddSingleton<INuevaEmpresaNotifier, NuevaEmpresaNotifier>();
        _ = services.AddSingleton<IPlatformNotificationSettings, PlatformNotificationSettings>();

        if (emailOptions.IsDisabled)
        {
            _ = services.AddSingleton<IEmailSender, DisabledEmailSender>();
        }
        else if (emailOptions.Provider.Equals(EmailOptions.ProviderSmtp, StringComparison.OrdinalIgnoreCase))
        {
            _ = services.AddSingleton<IEmailSender, SmtpEmailSender>();
        }
        else
        {
            _ = services.AddSingleton(new EmailClient(emailOptions.AzureCommunication.ConnectionString));
            _ = services.AddSingleton<IEmailSender, AzureCommunicationEmailSender>();
        }
    }

    private static void ConfigurePresidioClient(HttpClient client, IConfiguration configuration)
    {
        var presidioUrl = configuration["PresidioApi:BaseUrl"] ?? throw new InvalidOperationException("CRITICAL: Presidio URL (PresidioApi:BaseUrl) is not configured.");
        client.BaseAddress = new Uri(presidioUrl);
        client.Timeout = TimeSpan.FromSeconds(60);

        // Shared secret that Presidio requires on every call; it must match PRESIDIO_INTERNAL_KEY on its side
        var presidioKey = configuration["PresidioApi:InternalKey"];
        if (!string.IsNullOrWhiteSpace(presidioKey))
        {
            client.DefaultRequestHeaders.Add("X-Internal-Key", presidioKey);
        }
    }

    // The database flag wins over the token, so a change made in the database also applies to live access tokens
    private static void SyncFlagClaim(ClaimsPrincipal? principal, string claimType, bool enabled)
    {
        if (principal?.Identity is not ClaimsIdentity identity)
        {
            return;
        }

        foreach (var claim in identity.FindAll(claimType).ToList())
        {
            identity.RemoveClaim(claim);
        }

        if (enabled)
        {
            identity.AddClaim(new Claim(claimType, "true"));
        }
    }
}
