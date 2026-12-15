using MediatR;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SOFIA.Application.Security.Commands.ForgotPassword;

namespace SOFIA.Infrastructure.Services;

public class PasswordRecoveryWorker(PasswordRecoveryQueue queue, IServiceScopeFactory scopeFactory, ILogger<PasswordRecoveryWorker> logger) : BackgroundService
{
    private static readonly TimeSpan PerItemTimeout = TimeSpan.FromSeconds(60);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var email in queue.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                timeout.CancelAfter(PerItemTimeout);
                using var scope = scopeFactory.CreateScope();
                _ = await scope.ServiceProvider.GetRequiredService<ISender>().Send(new SendPasswordRecoveryCommand(email), timeout.Token);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
            {
                // One bad item must not stop the worker: the user can simply ask again
                logger.LogError(ex, "A password recovery request could not be processed.");
            }
        }
    }
}
