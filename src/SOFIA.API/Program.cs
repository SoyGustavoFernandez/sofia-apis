using SOFIA.API.Services;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application;
using SOFIA.Infrastructure;
using SOFIA.Domain;
using SOFIA.SharedKernel;
using Serilog;
using Serilog.Formatting.Compact;

using System.IdentityModel.Tokens.Jwt;

JwtSecurityTokenHandler.DefaultInboundClaimTypeMap.Clear();

var builder = WebApplication.CreateBuilder(args);

// --- Structured Logging with Serilog ---
builder.Host.UseSerilog((ctx, cfg) => cfg
    .ReadFrom.Configuration(ctx.Configuration)
    .Enrich.FromLogContext()
    .Enrich.WithMachineName()
    .WriteTo.Console(new CompactJsonFormatter())
    .WriteTo.File(
        new CompactJsonFormatter(),
        path: "logs/sofia-.log",
        rollingInterval: RollingInterval.Day,
        retainedFileCountLimit: 30,
        fileSizeLimitBytes: 50 * 1024 * 1024,
        rollOnFileSizeLimit: true));

// --- HSTS ---
_ = builder.Services.AddHsts(options =>
{
    options.MaxAge = TimeSpan.FromDays(365);
    options.IncludeSubDomains = true;
});

// --- CORS Configuration ---
var allowedOrigins = builder.Configuration.GetSection("AllowedOrigins").Get<string[]>();
_ = builder.Services.AddCors(options =>
{
    options.AddPolicy("SofiaCorsPolicy", policy =>
    {
        string[] origins;
        if (builder.Environment.IsDevelopment())
        {
            origins = ["http://localhost:4200", "https://localhost:4200"];
        }
        else
        {
            if (allowedOrigins == null || allowedOrigins.Length == 0)
            {
                throw new InvalidOperationException("CRITICAL: 'AllowedOrigins' is not configured for the production environment.");
            }

            origins = allowedOrigins;
        }

        // Only what the SPA really sends: the credentials-bearing policy must not accept arbitrary methods or headers
        _ = policy.WithOrigins(origins)
                  .WithMethods("GET", "POST", "PUT", "PATCH", "DELETE")
                  .WithHeaders("Authorization", "Content-Type", "Accept", RequireCsrfHeaderAttribute.HeaderName)
                  .AllowCredentials();
    });
});

// --- Container Services ---
_ = builder.Services.AddControllers();
_ = builder.Services.AddApiVersioning(options =>
{
    options.DefaultApiVersion = new ApiVersion(1, 0);
    options.AssumeDefaultVersionWhenUnspecified = true;
    options.ReportApiVersions = true;
});

// Modern Error Handling
_ = builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
_ = builder.Services.AddProblemDetails();

// --- Forwarded Headers ---
_ = builder.Services.AddSofiaForwardedHeaders(builder.Configuration);

// --- Rate Limiting ---
_ = builder.Services.AddSofiaRateLimiting();

// Infrastructure Services
_ = builder.Services.AddHttpContextAccessor();

// Clean Architecture Layers Registration
_ = builder.Services.AddScoped<ICurrentUser, CurrentUser>();
_ = builder.Services.AddSingleton<IPermissionCatalog, PermissionCatalog>();
_ = builder.Services.AddSharedKernel();
_ = builder.Services.AddDomain();
_ = builder.Services.AddApplication();
_ = builder.Services.AddInfrastructure(builder.Configuration, builder.Environment);

var app = builder.Build();

// --- HTTP Request Pipeline ---
// First, so logging, rate limiting and auditing all see the real client IP
_ = app.UseForwardedHeaders();
// Outside the exception handler so request logs record the final status, not a 500 for handled exceptions
_ = app.UseSerilogRequestLogging();
_ = app.UseExceptionHandler();
_ = app.UseMiddleware<SecurityHeadersMiddleware>();

if (!app.Environment.IsDevelopment())
{
    _ = app.UseHsts();
}

_ = app.UseHttpsRedirection();

_ = app.UseCors("SofiaCorsPolicy");

_ = app.UseAuthentication();
_ = app.UseMiddleware<PasswordChangeRequiredMiddleware>();
_ = app.UseAuthorization();
_ = app.UseRateLimiter();

_ = app.MapControllers();

// Health Check Endpoint (anonymous, so it exposes no version or environment details); answers 503 when the database is unreachable
_ = app.MapGet("/health", async (SOFIA.Infrastructure.Persistence.ApplicationDbContext db, CancellationToken ct) =>
{
    var databaseUp = await db.Database.CanConnectAsync(ct);
    var body = new { Status = databaseUp ? "Healthy" : "Unhealthy", Timestamp = DateTimeOffset.UtcNow };
    return databaseUp ? Results.Ok(body) : Results.Json(body, statusCode: StatusCodes.Status503ServiceUnavailable);
})
.WithName("GetHealth")
.AllowAnonymous();

await app.RunAsync();
