using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Security.Commands.ForgotPassword;

public class ForgotPasswordCommandHandler(
    IApplicationDbContext context,
    IEmailSender emailSender,
    IFrontendLinks frontendLinks,
    ILogger<ForgotPasswordCommandHandler> logger) : IRequestHandler<ForgotPasswordCommand, Result>
{
    public async Task<Result> Handle(ForgotPasswordCommand request, CancellationToken cancellationToken)
    {
        var email = request.Email.Trim();
        // The same email may own one account in each of several companies
        var cuentas = await context.Cuentas
            .IgnoreQueryFilters([QueryFilters.Tenant])
            .Include(c => c.Empleado)
            .Where(c => !c.IsDeleted && c.CuentaActiva && c.Empleado != null && !c.Empleado.IsDeleted && c.Empleado.Email == email)
            .ToListAsync(cancellationToken);

        // Companies without an active subscription get no token, but the same response
        var pendientes = new List<(Cuenta Cuenta, string Token)>();
        foreach (var cuenta in cuentas)
        {
            if (await context.PuedeOperarAsync(cuenta, cancellationToken))
            {
                var (rawToken, tokenHash) = TokenHasher.GenerateRecoveryToken();
                cuenta.GenerateRecoveryToken(tokenHash);
                pendientes.Add((cuenta, rawToken));
            }
        }

        if (pendientes.Count > 0)
        {
            _ = await context.SaveChangesAsync(cancellationToken);
            await EnviarEnlacesAsync(pendientes, cancellationToken);
        }

        // Always succeed — never reveal whether the account exists (prevents user enumeration).
        return Result.Success();
    }

    private async Task EnviarEnlacesAsync(List<(Cuenta Cuenta, string Token)> pendientes, CancellationToken cancellationToken)
    {
        var ids = pendientes.Select(p => p.Cuenta.TenantId.GetValueOrDefault()).ToList();
        var empresas = await context.Empresas
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(e => ids.Contains(e.Id))
            .ToDictionaryAsync(e => e.Id, e => e.Nombre, cancellationToken);

        foreach (var (cuenta, token) in pendientes)
        {
            var empleado = cuenta.Empleado!;
            var empresa = empresas.GetValueOrDefault(cuenta.TenantId.GetValueOrDefault(), "SOFIA");
            var enlace = frontendLinks.PasswordReset(token, cuenta.NombreUsuario);
            var message = PasswordRecoveryEmail.Build(empleado.Email!, empleado.Nombres, cuenta.NombreUsuario, empresa, enlace);
            var sent = await emailSender.SendAsync(message, cancellationToken);
            if (sent.IsFailure)
            {
                // The token stays valid for its hour; the user can simply ask again
                logger.LogWarning("Password recovery email for account {CuentaId} could not be sent: {ErrorCode}", cuenta.Id, sent.Error.Code);
            }
        }
    }
}
