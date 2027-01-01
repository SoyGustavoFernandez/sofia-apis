using FluentAssertions;
using SOFIA.Application.Ventas.Commands.CreateVenta;
using SOFIA.Application.Ventas.Common;

namespace SOFIA.UnitTests.Ventas;

public class DescuentosTests
{
    private static CreateVentaDetailDto Linea(decimal? porcentaje = null, decimal? monto = null, string? motivo = "Cliente frecuente") =>
        new(Guid.NewGuid(), 10m, DescuentoPorcentaje: porcentaje, DescuentoMonto: monto, DescuentoMotivo: motivo);

    [Fact]
    public void PrecioNeto_ShouldApplyAPercentageOrAnAmount()
    {
        _ = Descuentos.PrecioNeto(Linea(porcentaje: 10m), 2m, 10m, 10m).Value.Should().Be(1.80m);
        _ = Descuentos.PrecioNeto(Linea(monto: 1m), 2m, 10m, 10m).Value.Should().Be(1.90m);
    }

    [Fact]
    public void PrecioNeto_ShouldRejectADiscountOverTheLimit_OrWithoutReason()
    {
        _ = Descuentos.PrecioNeto(Linea(porcentaje: 11m), 2m, 10m, 10m).Error.Code.Should().Be("Venta.Descuento.SobreElTope");
        _ = Descuentos.PrecioNeto(Linea(porcentaje: 5m, motivo: " "), 2m, 10m, 10m).Error.Code.Should().Be("Venta.Descuento.SinMotivo");
    }

    [Fact]
    public void PrecioNeto_ShouldNeverGiveALineAway() =>
        Descuentos.PrecioNeto(Linea(porcentaje: 100m), 2m, 10m, 100m).IsFailure.Should().BeTrue();

    [Fact]
    public void PrecioNeto_ShouldKeepTheListPrice_WhenThereIsNoDiscount() =>
        Descuentos.PrecioNeto(Linea(motivo: null), 2m, 10m, 0m).Value.Should().Be(2m);
}
