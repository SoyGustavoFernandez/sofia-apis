using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Empresas.Common;

public static class CupoPlan
{
    public static Error LimiteSucursales(int limite) => Limite("Plan.LimiteSucursales", "The plan does not allow more branches.", limite);

    public static Error LimiteUsuarios(int limite) => Limite("Plan.LimiteUsuarios", "The plan does not allow more active users.", limite);

    public static Error LimiteLecturasIa(int limite) => Limite("Plan.LimiteLecturasIa", "The plan's AI readings for this period are used up.", limite);

    // Locks the company row until the command's transaction ends, so two requests cannot both take the last slot
    public static async Task<Result> ValidarCupoSucursalesAsync(this IApplicationDbContext context, Guid empresaId, int nuevas, CancellationToken cancellationToken)
    {
        var limites = await context.BloquearLimitesAsync(empresaId, cancellationToken);
        if (limites is null)
        {
            return Result.Success();
        }

        var actuales = await context.Sucursales.CountAsync(s => s.TenantId == empresaId && !s.IsDeleted, cancellationToken);
        return actuales + nuevas > limites.Sucursales ? Result.Failure(LimiteSucursales(limites.Sucursales)) : Result.Success();
    }

    public static async Task<Result> ValidarCupoUsuariosAsync(this IApplicationDbContext context, Guid empresaId, CancellationToken cancellationToken)
    {
        var limites = await context.BloquearLimitesAsync(empresaId, cancellationToken);
        if (limites is null)
        {
            return Result.Success();
        }

        var activos = await context.Cuentas.CountAsync(c => c.TenantId == empresaId && c.CuentaActiva && !c.IsDeleted, cancellationToken);
        return activos + 1 > limites.Usuarios ? Result.Failure(LimiteUsuarios(limites.Usuarios)) : Result.Success();
    }

    // Every signed-in user belongs to a stored company, otherwise the subscription check would already have rejected them
    private static async Task<LimitesPlan?> BloquearLimitesAsync(this IApplicationDbContext context, Guid empresaId, CancellationToken cancellationToken)
    {
        await context.BloquearEmpresaAsync(empresaId, cancellationToken);
        var empresa = await context.Empresas.AsNoTracking().FirstOrDefaultAsync(e => e.Id == empresaId, cancellationToken);
        return empresa?.LimitesEn(DateTimeOffset.UtcNow);
    }

    private static Error Limite(string codigo, string mensaje, int limite) =>
        Error.Conflict(codigo, mensaje) with { Params = new Dictionary<string, string> { ["limite"] = limite.ToString(CultureInfo.InvariantCulture) } };
}
