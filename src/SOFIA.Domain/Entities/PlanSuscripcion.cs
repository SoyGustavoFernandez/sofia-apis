namespace SOFIA.Domain.Entities;

public enum PlanSuscripcion
{
    Botica = 1,
    Farmacia = 2,
    Cadena = 3,
    Corporativo = 4
}

public sealed record LimitesPlan(int Sucursales, int Usuarios, int LecturasIa)
{
    public const int TrialLecturasIa = 30;
    public const int LecturasPorPaquete = 100;

    public static LimitesPlan Prueba => De(PlanSuscripcion.Farmacia) with { LecturasIa = TrialLecturasIa };

    // Corporativo is negotiated per company; these numbers apply only while the operator has not set its own
    public static LimitesPlan De(PlanSuscripcion plan) => plan switch
    {
        PlanSuscripcion.Botica => new(1, 3, 30),
        PlanSuscripcion.Farmacia => new(3, 10, 100),
        PlanSuscripcion.Cadena or PlanSuscripcion.Corporativo => new(10, 30, 300),
        _ => throw new ArgumentOutOfRangeException(nameof(plan), plan, null)
    };
}
