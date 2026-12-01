using FluentAssertions;
using SOFIA.Domain.Entities;

namespace SOFIA.UnitTests.Transferencias.Domain;

public class LineaSolicitudTransferenciaTests
{
    private static readonly DateTimeOffset Ahora = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    private static LineaSolicitudTransferencia CrearLinea() => LineaSolicitudTransferencia.Crear(Guid.NewGuid(),
        PresentacionVenta.Create(Guid.NewGuid(), Guid.NewGuid(), "Caja", 2, 1).Value!, 10).Value!;

    [Fact]
    public void Reservar_AceptacionParcial_ConservaPedidoYVenceEn24Horas()
    {
        var linea = CrearLinea();
        _ = linea.ReservaHasta.Should().BeNull();
        _ = linea.Reservar(3, 6, Ahora).IsSuccess.Should().BeTrue();
        _ = linea.CantidadSolicitada.Should().Be(10);
        _ = linea.CantidadAceptada.Should().Be(3);
        _ = linea.ReservaHasta.Should().Be(Ahora.AddDays(1));
    }

    [Theory]
    [InlineData(0, 20)]
    [InlineData(11, 22)]
    [InlineData(6, 10)]
    public void Reservar_CantidadInvalida_NoReserva(int cantidad, int disponibleBase)
    {
        var linea = CrearLinea();
        _ = linea.Reservar(cantidad, disponibleBase, Ahora).IsFailure.Should().BeTrue();
        _ = linea.ReservaHasta.Should().BeNull();
    }

    [Fact]
    public void ReducirReserva_NoProrrogaPlazoNiPermiteAumentos()
    {
        var linea = CrearLinea();
        _ = linea.Reservar(6, 12, Ahora);
        _ = linea.ReducirReserva(7, Ahora).IsFailure.Should().BeTrue();
        _ = linea.ReducirReserva(4, Ahora.AddHours(12)).IsSuccess.Should().BeTrue();
        _ = linea.CantidadAceptada.Should().Be(4);
        _ = linea.ReducirReserva(2, Ahora.AddHours(24)).IsFailure.Should().BeTrue();
        _ = linea.ReservaHasta.Should().Be(Ahora.AddHours(24));
        linea.LiberarReserva();
        _ = linea.ReservaHasta.Should().BeNull();
        _ = linea.CantidadAceptada.Should().Be(4);
    }
}
