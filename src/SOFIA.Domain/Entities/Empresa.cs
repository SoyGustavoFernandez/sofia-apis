using SOFIA.Domain.Common;
using SOFIA.Domain.ValueObjects;

namespace SOFIA.Domain.Entities;

public enum EstadoEmpresa
{
    TrialActivo = 0,
    Activo = 1,
    Suspendido = 2,
    Cancelado = 3
}

public sealed class Empresa : BaseEntity
{
    private Empresa() { }

    public string Nombre { get; private set; } = string.Empty;
    public Ruc? RUC { get; private set; }
    public EstadoEmpresa Estado { get; private set; }
    public DateTimeOffset FechaInicioTrial { get; private set; }
    public DateTimeOffset FechaVencimiento { get; private set; }

    // Off by default: when on, simple-prescription products also need a registered prescription
    public bool ExigirRegistroReceta { get; private set; }

    // AI prescription reading sends the image to Google, so it stays off until a company admin accepts that
    public DateTimeOffset? AnalisisRecetaIaActivadoEn { get; private set; }
    public string? AnalisisRecetaIaActivadoPor { get; private set; }
    public const int AnalisisRecetaIaActivadoPorMaxLength = 100;

    public bool AnalisisRecetaIaActivo => AnalisisRecetaIaActivadoEn is not null;

    // Activating again keeps the first acceptance on record
    public void ActivarAnalisisRecetaIa(string usuario)
    {
        if (AnalisisRecetaIaActivo)
        {
            return;
        }

        AnalisisRecetaIaActivadoEn = DateTimeOffset.UtcNow;
        AnalisisRecetaIaActivadoPor = usuario.Length > AnalisisRecetaIaActivadoPorMaxLength ? usuario[..AnalisisRecetaIaActivadoPorMaxLength] : usuario;
    }

    public void DesactivarAnalisisRecetaIa()
    {
        AnalisisRecetaIaActivadoEn = null;
        AnalisisRecetaIaActivadoPor = null;
    }

    public bool EstaVigente => EstaVigenteEn(DateTimeOffset.UtcNow);

    // Single subscription rule shared by the DTOs, login, token refresh and every authenticated request
    public bool EstaVigenteEn(DateTimeOffset ahora) =>
        !IsDeleted &&
        (Estado == EstadoEmpresa.Activo || Estado == EstadoEmpresa.TrialActivo) &&
        FechaVencimiento > ahora;

    // Largest discount a sale line may carry
    public decimal DescuentoMaximoPorcentaje { get; private set; } = DescuentoMaximoPorDefecto;
    public const decimal DescuentoMaximoPorDefecto = 10m;

    public Result EstablecerDescuentoMaximo(decimal porcentaje)
    {
        if (porcentaje is < 0 or > 100)
        {
            return Result.Failure(Error.Validation("Empresa.DescuentoMaximo", "The maximum discount must be between 0 and 100."));
        }

        DescuentoMaximoPorcentaje = porcentaje;
        return Result.Success();
    }

    public PlanSuscripcion Plan { get; private set; }

    // Operator overrides for extras and corporativo; null means the plan's default
    public int? LimiteSucursales { get; private set; }
    public int? LimiteUsuarios { get; private set; }
    public int? LimiteLecturasIa { get; private set; }
    public const int LimiteMaximo = 100000;

    // Paid companies count AI readings in 30-day cycles from this instant
    public DateTimeOffset? InicioCicloLecturas { get; private set; }
    public int LecturasExtra { get; private set; }
    public DateTimeOffset? LecturasExtraPeriodo { get; private set; }
    public const int DiasCicloLecturas = 30;

    private static readonly Error LimitesRequeridosError =
        Error.Validation("Empresa.Plan.LimitesRequeridos", "The corporativo plan needs its three limits.");

    public LimitesPlan LimitesEn(DateTimeOffset ahora)
    {
        var porDefecto = Estado == EstadoEmpresa.TrialActivo ? LimitesPlan.Prueba : LimitesPlan.De(Plan);
        var extra = LecturasExtraPeriodo == PeriodoLecturasEn(ahora) ? LecturasExtra : 0;
        return new LimitesPlan(
            LimiteSucursales ?? porDefecto.Sucursales,
            LimiteUsuarios ?? porDefecto.Usuarios,
            (LimiteLecturasIa ?? porDefecto.LecturasIa) + extra);
    }

    // The whole trial is a single period, even when it is extended
    public DateTimeOffset PeriodoLecturasEn(DateTimeOffset ahora)
    {
        if (Estado == EstadoEmpresa.TrialActivo)
        {
            return FechaInicioTrial;
        }

        var inicio = InicioCicloLecturas ?? FechaInicioTrial;
        var ciclos = Math.Max(0, (int)((ahora - inicio).TotalDays / DiasCicloLecturas));
        return inicio.AddDays(ciclos * DiasCicloLecturas);
    }

    public Result DefinirLimites(int? sucursales, int? usuarios, int? lecturasIa)
    {
        if (sucursales is < 1 or > LimiteMaximo || usuarios is < 1 or > LimiteMaximo || lecturasIa is < 0 or > LimiteMaximo)
        {
            return Result.Failure(Error.Validation("Empresa.Plan.Limite", "A limit is out of range."));
        }

        if (Plan == PlanSuscripcion.Corporativo && (sucursales is null || usuarios is null || lecturasIa is null))
        {
            return Result.Failure(LimitesRequeridosError);
        }

        LimiteSucursales = sucursales;
        LimiteUsuarios = usuarios;
        LimiteLecturasIa = lecturasIa;
        return Result.Success();
    }

    public void AgregarPaquetesLecturas(int paquetes, DateTimeOffset ahora)
    {
        var periodo = PeriodoLecturasEn(ahora);
        var vigentes = LecturasExtraPeriodo == periodo ? LecturasExtra : 0;
        LecturasExtra = vigentes + (paquetes * LimitesPlan.LecturasPorPaquete);
        LecturasExtraPeriodo = periodo;
    }

    public ICollection<Sucursal> Sucursales { get; private set; } = [];

    private const int DiasTrial = 30;

    private static readonly Error FechaVencimientoPasadaError =
        Error.Validation("Empresa.Suscripcion.FechaVencimiento", "The expiry date must be in the future.");

    public static Result<Empresa> Create(string nombre, string? ruc = null, PlanSuscripcion plan = PlanSuscripcion.Farmacia)
    {
        if (string.IsNullOrWhiteSpace(nombre))
        {
            return Result.Failure<Empresa>(Error.Validation("Empresa.Nombre", "Nombre is required."));
        }

        Ruc? rucVo = null;
        if (ruc is not null)
        {
            var rucResult = Ruc.Create(ruc);
            if (rucResult.IsFailure)
            {
                return Result.Failure<Empresa>(rucResult.Error);
            }
            rucVo = rucResult.Value;
        }

        var ahora = DateTimeOffset.UtcNow;
        var empresa = new Empresa
        {
            Nombre = nombre,
            RUC = rucVo,
            Estado = EstadoEmpresa.TrialActivo,
            FechaInicioTrial = ahora,
            FechaVencimiento = ahora.AddDays(DiasTrial),
            ExigirRegistroReceta = false,
            Plan = plan
        };
        empresa.TenantId = empresa.Id;
        return Result.Success(empresa);
    }

    public void CambiarExigirRegistroReceta(bool exigir) => ExigirRegistroReceta = exigir;

    public Result Update(string nombre, string? ruc)
    {
        if (string.IsNullOrWhiteSpace(nombre))
        {
            return Result.Failure(Error.Validation("Empresa.Nombre", "Nombre is required."));
        }

        Ruc? rucVo = null;
        if (ruc is not null)
        {
            var rucResult = Ruc.Create(ruc);
            if (rucResult.IsFailure)
            {
                return Result.Failure(rucResult.Error);
            }
            rucVo = rucResult.Value;
        }

        Nombre = nombre;
        RUC = rucVo;
        return Result.Success();
    }

    // A paid subscription is granted up to a date and expires on its own, exactly like the trial
    public Result ActivarSuscripcion(
        DateTimeOffset fechaVencimiento,
        PlanSuscripcion? plan = null,
        int? limiteSucursales = null,
        int? limiteUsuarios = null,
        int? limiteLecturasIa = null)
    {
        var ahora = DateTimeOffset.UtcNow;
        if (fechaVencimiento <= ahora)
        {
            return Result.Failure(FechaVencimientoPasadaError);
        }

        // A new plan drops the old overrides; renewing the same one keeps them unless new values arrive
        var nuevoPlan = plan ?? Plan;
        var conserva = nuevoPlan == Plan;
        var sucursales = limiteSucursales ?? (conserva ? LimiteSucursales : null);
        var usuarios = limiteUsuarios ?? (conserva ? LimiteUsuarios : null);
        var lecturas = limiteLecturasIa ?? (conserva ? LimiteLecturasIa : null);
        if (nuevoPlan == PlanSuscripcion.Corporativo && (sucursales is null || usuarios is null || lecturas is null))
        {
            return Result.Failure(LimitesRequeridosError);
        }

        // Renewing before expiry keeps the running reading cycle
        if (Estado != EstadoEmpresa.Activo || FechaVencimiento <= ahora || InicioCicloLecturas is null)
        {
            InicioCicloLecturas = ahora;
        }

        Plan = nuevoPlan;
        LimiteSucursales = sucursales;
        LimiteUsuarios = usuarios;
        LimiteLecturasIa = lecturas;
        Estado = EstadoEmpresa.Activo;
        FechaVencimiento = fechaVencimiento;
        return Result.Success();
    }

    public Result ExtenderTrial(DateTimeOffset fechaVencimiento)
    {
        if (Estado != EstadoEmpresa.TrialActivo)
        {
            return Result.Failure(Error.Conflict("Empresa.Suscripcion.NoEstaEnPrueba", "Only a company on trial can have its trial extended."));
        }

        if (fechaVencimiento <= DateTimeOffset.UtcNow)
        {
            return Result.Failure(FechaVencimientoPasadaError);
        }

        FechaVencimiento = fechaVencimiento;
        return Result.Success();
    }

    public void Suspender() => Estado = EstadoEmpresa.Suspendido;

    public void Cancelar() => Estado = EstadoEmpresa.Cancelado;
}
