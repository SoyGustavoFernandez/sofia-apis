using FluentAssertions;
using SOFIA.Domain.Entities;

namespace SOFIA.UnitTests.Plataforma;

public class AvisoEnviadoTests
{
    [Theory]
    [InlineData(8, null)]
    [InlineData(7, 7)]
    [InlineData(5, 7)]
    [InlineData(2, 7)]
    [InlineData(1, 1)]
    [InlineData(0, 1)]
    [InlineData(-1, null)]
    public void HitoPara_ShouldPickTheNoticeThatCorresponds(int diasRestantes, int? hito) =>
        _ = AvisoEnviado.HitoPara(diasRestantes).Should().Be(hito);

    [Fact]
    public void DiasRestantes_ShouldCountCalendarDaysAsSeenInPeru()
    {
        // 03:00 UTC on the 2nd is still the 1st in Peru
        var ahora = new DateTimeOffset(2026, 12, 2, 3, 0, 0, TimeSpan.Zero);
        var vencimiento = new DateTimeOffset(2026, 12, 8, 14, 0, 0, TimeSpan.Zero);

        _ = AvisoEnviado.DiasRestantes(vencimiento, ahora).Should().Be(7);
    }

    private static readonly DateTimeOffset Vencimiento = new(2026, 3, 1, 23, 59, 0, TimeSpan.FromHours(-5));

    [Theory]
    [InlineData("2026-03-02", false, null, null, AvisoEnviado.HitoVencida)]
    [InlineData("2026-03-02", true, null, null, null)]
    [InlineData("2026-08-01", true, null, null, null)]
    [InlineData("2026-08-02", true, null, null, AvisoEnviado.HitoPrimerAvisoEliminacion)]
    [InlineData("2026-08-02", false, null, null, AvisoEnviado.HitoPrimerAvisoEliminacion)]
    [InlineData("2026-08-24", true, "2026-08-02", null, null)]
    [InlineData("2026-08-25", true, "2026-08-02", null, AvisoEnviado.HitoUltimoAvisoEliminacion)]
    [InlineData("2026-08-26", true, "2026-08-02", "2026-08-25", null)]
    [InlineData("2026-09-10", true, "2026-08-20", null, null)]
    [InlineData("2026-09-12", true, "2026-08-20", null, AvisoEnviado.HitoUltimoAvisoEliminacion)]
    public void HitoTrasVencer_ShouldPickTheNoticeThatCorresponds(string hoy, bool vencidaAvisada, string? primero, string? ultimo, int? hito) =>
        _ = AvisoEnviado.HitoTrasVencer(Vencimiento, Dia(hoy)!.Value, vencidaAvisada, Dia(primero), Dia(ultimo)).Should().Be(hito);

    [Theory]
    [InlineData(null, null, "2026-09-01")]
    [InlineData("2026-08-02", "2026-08-25", "2026-09-01")]
    [InlineData("2026-08-20", null, "2026-09-19")]
    [InlineData("2026-08-02", "2026-08-30", "2026-09-06")]
    public void FechaEliminacion_ShouldNeverGiveLessWarningThanPromised(string? primero, string? ultimo, string esperada) =>
        _ = AvisoEnviado.FechaEliminacion(Vencimiento, Dia(primero), Dia(ultimo)).Should().Be(Dia(esperada)!.Value);

    private static DateOnly? Dia(string? texto) => texto is null ? null : DateOnly.ParseExact(texto, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
}
