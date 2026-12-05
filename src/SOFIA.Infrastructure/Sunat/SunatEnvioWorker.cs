using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Application.Sunat;
using SOFIA.Application.Sunat.Envios;

namespace SOFIA.Infrastructure.Sunat;

// Outbox sender for SUNAT documents; assumes a single API instance, a second one could send the same queue concurrently
public sealed class SunatEnvioWorker(IServiceScopeFactory scopeFactory, IOptions<SunatBillingOptions> options, ILogger<SunatEnvioWorker> logger) : BackgroundService
{
    private static readonly TimeSpan EsperaMinima = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan EsperaMaxima = TimeSpan.FromMinutes(30);

    // In-memory backoff of companies whose credentials were refused, it resets on restart
    private readonly Dictionary<Guid, (DateTimeOffset Hasta, TimeSpan Espera)> _bloqueadas = [];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("SUNAT delivery worker starting.");
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(options.Value.PollSeconds));
        do
        {
            try
            {
                await ProcesarCicloAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "SUNAT delivery cycle failed.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task ProcesarCicloAsync(CancellationToken stoppingToken)
    {
        List<Guid> empresas;
        using (var scope = scopeFactory.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

            // No tenant in a background job: every enabled company is processed
            empresas = await context.SUNATConfiguraciones
                .IgnoreQueryFilters([QueryFilters.Tenant])
                .AsNoTracking()
                .Where(c => c.Habilitado && c.TenantId != null)
                .Select(c => c.TenantId!.Value)
                .ToListAsync(stoppingToken);
        }

        foreach (var empresaId in empresas)
        {
            if (_bloqueadas.TryGetValue(empresaId, out var bloqueo) && bloqueo.Hasta > DateTimeOffset.UtcNow)
            {
                continue;
            }

            try
            {
                await ProcesarEmpresaAsync(empresaId, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "SUNAT delivery failed for company {EmpresaId}.", empresaId);
            }
        }
    }

    // One scope per company so a failure or a tracked entity never leaks into the next one
    private async Task ProcesarEmpresaAsync(Guid empresaId, CancellationToken stoppingToken)
    {
        using var scope = scopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var config = await context.SUNATConfiguraciones
            .IgnoreQueryFilters([QueryFilters.Tenant])
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.TenantId == empresaId && c.Habilitado, stoppingToken);
        if (config is null)
        {
            return;
        }

        var apiKey = scope.ServiceProvider.GetRequiredService<ISecretosSunat>().Descifrar(config.ApiKeyCifrada, empresaId, PropositoSecretoSunat.ApiKey);
        if (!apiKey.IsSuccess)
        {
            logger.LogError("SUNAT API key of company {EmpresaId} cannot be decrypted: {Code}.", empresaId, apiKey.Error.Code);
            Bloquear(empresaId);
            return;
        }

        var processor = scope.ServiceProvider.GetRequiredService<SunatEnvioProcessor>();
        if (await processor.ProcesarAsync(config, apiKey.Value, stoppingToken))
        {
            _ = _bloqueadas.Remove(empresaId);
            return;
        }

        logger.LogWarning("SUNAT billing API refused the credentials of company {EmpresaId}; backing off.", empresaId);
        Bloquear(empresaId);
    }

    private void Bloquear(Guid empresaId)
    {
        var espera = _bloqueadas.TryGetValue(empresaId, out var previo) ? TimeSpan.FromTicks(Math.Min(previo.Espera.Ticks * 2, EsperaMaxima.Ticks)) : EsperaMinima;
        _bloqueadas[empresaId] = (DateTimeOffset.UtcNow + espera, espera);
    }
}
