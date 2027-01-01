using SOFIA.Domain.Common;

namespace SOFIA.Domain.Entities;

// A notice that already went out: about one company's expiry date, or (without company) the owner's summary of one day
public sealed class AvisoEnviado : BaseEntity
{
    private static readonly TimeSpan Peru = TimeSpan.FromHours(-5);

    public const int DiasPrimerAviso = 7;
    public const int DiasUltimoAviso = 1;
    public const int DiasResumen = 0;

    // Promised in section 7 of the terms: data is kept this long after expiry, with two notices before it can be deleted
    public const int MesesConservacion = 6;
    public const int DiasPrimerAvisoEliminacion = 30;
    public const int DiasUltimoAvisoEliminacion = 7;

    // Notices sent after the expiry are stored as negative milestones, so they never clash with the ones sent before it
    public const int HitoVencida = -1;
    public const int HitoUltimoAvisoEliminacion = -DiasUltimoAvisoEliminacion;
    public const int HitoPrimerAvisoEliminacion = -DiasPrimerAvisoEliminacion;

    private AvisoEnviado() { }

    public Guid? EmpresaId { get; private set; }
    public DateOnly Fecha { get; private set; }
    public int Dias { get; private set; }

    public static DateOnly DiaEnPeru(DateTimeOffset instante) => DateOnly.FromDateTime(instante.ToOffset(Peru).DateTime);

    // Calendar days between today and the expiry day, both as seen in Peru
    public static int DiasRestantes(DateTimeOffset vencimiento, DateTimeOffset ahora) =>
        DiaEnPeru(vencimiento).DayNumber - DiaEnPeru(ahora).DayNumber;

    // The notice that corresponds today; a missed day is caught up, and the last one replaces a missed first one
    public static int? HitoPara(int diasRestantes) => diasRestantes switch
    {
        < 0 or > DiasPrimerAviso => null,
        <= DiasUltimoAviso => DiasUltimoAviso,
        _ => DiasPrimerAviso
    };

    // The first day the data may be deleted; a late notice pushes it back, so nobody gets less warning than promised
    public static DateOnly FechaEliminacion(DateTimeOffset vencimiento, DateOnly? primerAviso = null, DateOnly? ultimoAviso = null)
    {
        var fecha = DiaEnPeru(vencimiento).AddMonths(MesesConservacion);
        if (primerAviso?.AddDays(DiasPrimerAvisoEliminacion) is { } trasPrimero && trasPrimero > fecha)
        {
            fecha = trasPrimero;
        }

        return ultimoAviso?.AddDays(DiasUltimoAvisoEliminacion) is { } trasUltimo && trasUltimo > fecha ? trasUltimo : fecha;
    }

    // The notice an expired company is due today, given the ones it already got; at most one per run
    public static int? HitoTrasVencer(DateTimeOffset vencimiento, DateOnly hoy, bool vencidaAvisada, DateOnly? primerAviso, DateOnly? ultimoAviso)
    {
        if (primerAviso is null)
        {
            if (hoy >= FechaEliminacion(vencimiento).AddDays(-DiasPrimerAvisoEliminacion))
            {
                return HitoPrimerAvisoEliminacion;
            }

            return vencidaAvisada ? null : HitoVencida;
        }

        var tocaElUltimo = ultimoAviso is null && hoy >= FechaEliminacion(vencimiento, primerAviso).AddDays(-DiasUltimoAvisoEliminacion);
        return tocaElUltimo ? HitoUltimoAvisoEliminacion : null;
    }

    public static AvisoEnviado DeEmpresa(Guid empresaId, DateTimeOffset vencimiento, int hito) =>
        new() { EmpresaId = empresaId, TenantId = empresaId, Fecha = DiaEnPeru(vencimiento), Dias = hito };

    public static AvisoEnviado ResumenDelDia(DateTimeOffset ahora) => new() { Fecha = DiaEnPeru(ahora), Dias = DiasResumen };
}
