using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Common.Extensions;

public static class SecurityAuditExtensions
{
    // Anonymous flows bypass AuditBehavior, so the account owner is recorded as the actor
    public static void RegistrarEventoDeCuenta(this IApplicationDbContext context, Cuenta cuenta, string evento, string? ip) =>
        context.RegistrarEvento(cuenta.EmpleadoId, AuditTablas.Cuentas, cuenta.Id, evento, ip, cuenta.TenantId);

    public static void RegistrarEvento(this IApplicationDbContext context, Guid empleadoId, string tabla, Guid registroId, string evento, string? ip, Guid? tenantId)
    {
        var entrada = AuditoriaEventoSeguridad.Create(empleadoId, tabla, registroId, evento, null, null, ip, tenantId: tenantId);
        if (entrada.IsSuccess)
        {
            _ = context.AuditoriasEventosSeguridad.Add(entrada.Value);
        }
    }
}
