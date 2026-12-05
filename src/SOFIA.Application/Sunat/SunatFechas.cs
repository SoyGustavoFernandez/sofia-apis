namespace SOFIA.Application.Sunat;

// SOFIA stores UTC and SUNAT expects the date and time of Lima, which has no daylight saving time
public static class SunatFechas
{
    private static readonly TimeSpan DesfaseLima = TimeSpan.FromHours(-5);

    public static (DateOnly Fecha, TimeOnly Hora) Lima(DateTime utc)
    {
        var lima = DateTime.SpecifyKind(utc, DateTimeKind.Utc) + DesfaseLima;
        return (DateOnly.FromDateTime(lima), new TimeOnly(lima.Hour, lima.Minute, lima.Second));
    }
}
