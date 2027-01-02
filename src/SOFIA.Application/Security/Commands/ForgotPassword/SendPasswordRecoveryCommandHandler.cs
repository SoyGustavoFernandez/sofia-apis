using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Security.Commands.ForgotPassword;

public class SendPasswordRecoveryCommandHandler(
    IApplicationDbContext context,
    IEmailSender emailSender,
    IFrontendLinks frontendLinks,
    ILogger<SendPasswordRecoveryCommandHandler> logger) : IRequestHandler<SendPasswordRecoveryCommand, Result>
{
    // A second request inside this window gets no new email, so one inbox cannot be flooded
    public static readonly TimeSpan MinTimeBetweenEmails = TimeSpan.FromMinutes(5);

    public async Task<Result> Handle(SendPasswordRecoveryCommand request, CancellationToken cancellationToken)
    {
        var email = request.Email.Trim();
        // The same email may own one account in each of several companies
        var cuentas = await context.Cuentas
            .IgnoreQueryFilters([QueryFilters.Tenant])
            .Include(c => c.Empleado)
            .Where(c => !c.IsDeleted && c.CuentaActiva && c.Empleado != null && !c.Empleado.IsDeleted && c.Empleado.Email == email)
            .ToListAsync(cancellationToken);

        var ids = cuentas.Select(c => c.TenantId.GetValueOrDefault()).ToList();
        var empresas = await context.Empresas
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(e => ids.Contains(e.Id) && !e.IsDeleted)
            .ToDictionaryAsync(e => e.Id, e => e.Nombre, cancellationToken);

        // Expired or suspended companies also get a link: login still rejects them, but they can come back
        var pendientes = new List<(Cuenta Cuenta, string Empresa, string Token)>();
        foreach (var cuenta in cuentas)
        {
            var existe = empresas.TryGetValue(cuenta.TenantId.GetValueOrDefault(), out var empresa);
            if ((existe || cuenta.EsAdminPlataforma) && !cuenta.RecoveryTokenIssuedWithin(MinTimeBetweenEmails))
            {
                var (rawToken, tokenHash) = TokenHasher.GenerateRecoveryToken();
                cuenta.GenerateRecoveryToken(tokenHash);
                pendientes.Add((cuenta, empresa ?? "Kompila Farmacia", rawToken));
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

    private async Task EnviarEnlacesAsync(List<(Cuenta Cuenta, string Empresa, string Token)> pendientes, CancellationToken cancellationToken)
    {
        foreach (var (cuenta, empresa, token) in pendientes)
        {
            var empleado = cuenta.Empleado!;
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
