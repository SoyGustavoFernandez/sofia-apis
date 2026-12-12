using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SOFIA.Application.Common.Extensions;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Application.Security.Commands.Login;
using SOFIA.Domain.Common;
using DomainRefreshToken = SOFIA.Domain.Entities.RefreshToken;

namespace SOFIA.Application.Security.Commands.RefreshToken;

public class RefreshTokenCommandHandler(
    IApplicationDbContext context,
    IJwtProvider jwtProvider,
    ICurrentUser currentUser,
    ILogger<RefreshTokenCommandHandler> logger) : IRequestHandler<RefreshTokenCommand, Result<LoginResult>>
{
    private static readonly TimeSpan RefreshTokenLifetime = TimeSpan.FromDays(7);

    public async Task<Result<LoginResult>> Handle(RefreshTokenCommand request, CancellationToken cancellationToken)
    {
        var hash = TokenHasher.HashToken(request.Token);
        var now = DateTimeOffset.UtcNow;

        // Anonymous request (cookie only): the tenant is resolved from the account itself
        var stored = await context.RefreshTokens
            .IgnoreQueryFilters([QueryFilters.Tenant])
            .FirstOrDefaultAsync(rt => rt.TokenHash == hash, cancellationToken);

        if (stored is null || stored.ExpiresAt <= now)
        {
            return InvalidToken();
        }

        if (stored.IsRevoked)
        {
            if (stored.IsReuseAttempt(now))
            {
                try
                {
                    await RevokeSessionAsync(stored.CuentaId, cancellationToken);
                }
                catch (DbUpdateConcurrencyException ex)
                {
                    // Another request touched one of the account's tokens meanwhile; the replay is still rejected
                    logger.LogWarning(ex, "Concurrent change while revoking the sessions of account {CuentaId}.", stored.CuentaId);
                }
            }

            return InvalidToken();
        }

        var cuenta = await context.Cuentas
            .IgnoreQueryFilters([QueryFilters.Tenant])
            // Only the account's own live roles: a stray link to a foreign or NULL-tenant role must never grant access
            .Include(c => c.Roles.Where(r => r.TenantId != null && !r.IsDeleted
                && r.Cuentas.Any(x => x.Id == stored.CuentaId && x.TenantId == r.TenantId)))
            .Include(c => c.Empleado).ThenInclude(e => e!.Sucursal_Base).ThenInclude(s => s!.Empresa)
            .FirstOrDefaultAsync(c => c.Id == stored.CuentaId && c.CuentaActiva && !c.IsDeleted, cancellationToken);

        if (cuenta is null)
        {
            return InvalidToken();
        }

        if (!cuenta.SucursalBasePerteneceAlTenant)
        {
            logger.LogWarning("Rejected refresh for account {CuentaId}: base branch belongs to another tenant.", cuenta.Id);
            return InvalidToken();
        }

        // Rejected without revoking: a revoked cookie replayed after reactivation would look like token theft
        if (!await context.PuedeOperarAsync(cuenta, cancellationToken))
        {
            logger.LogWarning("Rejected refresh for account {CuentaId}: company {EmpresaId} has no active subscription.", cuenta.Id, cuenta.TenantId);
            return InvalidToken();
        }

        // Rotate: revoke old token and issue a new pair
        stored.Revoke();

        var accessToken = jwtProvider.Generate(cuenta);
        var (rawToken, tokenHash) = TokenHasher.GenerateRefreshToken();
        var expiry = DateTimeOffset.UtcNow.Add(RefreshTokenLifetime);
        var newRefreshToken = DomainRefreshToken.Create(stored.CuentaId, tokenHash, expiry);
        _ = context.RefreshTokens.Add(newRefreshToken);

        try
        {
            _ = await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // A concurrent refresh rotated this token first; the loser gets no new pair so the session cannot fork
            return InvalidToken();
        }

        return Result.Success(new LoginResult(accessToken, rawToken, expiry, cuenta.RequiereCambioClave));
    }

    // A replayed rotated token means the cookie was copied: end every session of the account, including live access tokens
    private async Task RevokeSessionAsync(Guid cuentaId, CancellationToken cancellationToken)
    {
        logger.LogWarning("Refresh token reuse detected for account {CuentaId}; revoking all sessions.", cuentaId);

        await context.RevokeAllRefreshTokensAsync(cuentaId, cancellationToken);

        var cuenta = await context.Cuentas
            .IgnoreQueryFilters([QueryFilters.Tenant])
            .FirstOrDefaultAsync(c => c.Id == cuentaId, cancellationToken);
        if (cuenta is not null)
        {
            cuenta.InvalidateSecurityStamp();
            context.RegistrarEventoDeCuenta(cuenta, AuditEventos.SesionReuso, currentUser.ClientIpAddress);
        }

        _ = await context.SaveChangesAsync(cancellationToken);
    }

    private static Result<LoginResult> InvalidToken() => Result.Failure<LoginResult>(
        Error.Unauthorized("Auth.InvalidRefreshToken", "Refresh token is invalid or expired."), 401);
}
