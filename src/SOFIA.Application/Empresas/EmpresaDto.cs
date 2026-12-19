using SOFIA.Domain.Entities;

namespace SOFIA.Application.Empresas;

public record ConsumoPlan(int Sucursales, int Usuarios, int LecturasIa);

public record EmpresaDto(
    Guid Id,
    string Nombre,
    string? RUC,
    EstadoEmpresa Estado,
    DateTimeOffset FechaInicioTrial,
    DateTimeOffset FechaVencimiento,
    bool EstaVigente,
    int CantidadSucursales,
    bool ExigirRegistroReceta,
    PlanSuscripcion Plan,
    // Limits in force today, already including the plan defaults, overrides and extra reading packs
    LimitesPlan Limites,
    int? LimiteSucursales,
    int? LimiteUsuarios,
    int? LimiteLecturasIa,
    // What is used of each limit; only the single-company query fills it
    ConsumoPlan? Consumo = null
)
{
    public static EmpresaDto Desde(Empresa empresa) => new(
        empresa.Id,
        empresa.Nombre,
        empresa.RUC?.Value,
        empresa.Estado,
        empresa.FechaInicioTrial,
        empresa.FechaVencimiento,
        empresa.EstaVigente,
        empresa.Sucursales.Count(s => !s.IsDeleted),
        empresa.ExigirRegistroReceta,
        empresa.Plan,
        empresa.LimitesEn(DateTimeOffset.UtcNow),
        empresa.LimiteSucursales,
        empresa.LimiteUsuarios,
        empresa.LimiteLecturasIa);
}
