using FluentAssertions;
using SOFIA.Application.Compras.Common;

namespace SOFIA.UnitTests.Compras;

public class CumplimientoProveedorTests
{
    [Fact]
    public void Calcular_ShouldBe100_WhenEverythingArrived() =>
        CumplimientoProveedor.Calcular([(10m, 10m), (5m, 5m)]).Should().Be(100m);

    [Fact]
    public void Calcular_ShouldNeverRoundAShortfallUpTo100() =>
        CumplimientoProveedor.Calcular([(100_000m, 99_999m)]).Should().Be(99.99m);

    [Fact]
    public void Calcular_ShouldNotLetExtraUnitsHideAShortfall() =>
        CumplimientoProveedor.Calcular([(10m, 20m), (10m, 0m)]).Should().Be(50m);
}
