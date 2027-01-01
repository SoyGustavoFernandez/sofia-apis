using SOFIA.Application.Ventas.Common;
using SOFIA.Domain.Entities;
using SOFIA.IntegrationTests.Infrastructure;

namespace SOFIA.IntegrationTests.Ventas;

public class LoteAnteriorIntegrationTests : BaseIntegrationTest
{
    private readonly PosCatalogSeeder _seeder;

    public LoteAnteriorIntegrationTests(SofiaWebAppFactory factory) : base(factory)
    {
        CurrentUser.Empresa = Guid.NewGuid();
        _seeder = new PosCatalogSeeder(DbContext);
    }

    [Fact]
    public async Task SeOmitio_ShouldBeTrue_OnlyWhenAnOlderLotIsLeftOnTheShelf()
    {
        var (sucursal, _) = await _seeder.SeedSucursalAsync();
        var producto = await _seeder.SeedMedicamentoAsync("Producto fefo");
        var pronto = await _seeder.SeedLoteAsync(producto.Id, sucursal, 5m, DateTimeOffset.UtcNow.AddMonths(2));
        var tarde = await _seeder.SeedLoteAsync(producto.Id, sucursal, 5m, DateTimeOffset.UtcNow.AddMonths(8));

        async Task<bool> SeOmitio(params (Guid Lote, decimal Cantidad)[] lineas)
        {
            return await LoteAnterior.SeOmitioAsync(
            DbContext, sucursal, [.. lineas.Select(l => DetalleVenta.Create(l.Lote, l.Cantidad, 1m, 0m).Value!)], CancellationToken.None);
        }

        _ = (await SeOmitio((tarde.Id, 1m))).Should().BeTrue();
        _ = (await SeOmitio((pronto.Id, 1m))).Should().BeFalse();
        _ = (await SeOmitio((pronto.Id, 5m), (tarde.Id, 1m))).Should().BeFalse();
    }
}
