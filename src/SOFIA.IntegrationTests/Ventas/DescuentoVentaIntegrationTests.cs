using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Ventas.Commands.CreateVenta;
using SOFIA.Application.Ventas.Queries.ReporteDescuentos;
using SOFIA.Domain.Enums;
using SOFIA.IntegrationTests.Infrastructure;

namespace SOFIA.IntegrationTests.Ventas;

public class DescuentoVentaIntegrationTests : BaseIntegrationTest
{
    private readonly PosCatalogSeeder _seeder;

    public DescuentoVentaIntegrationTests(SofiaWebAppFactory factory) : base(factory)
    {
        CurrentUser.Empresa = Guid.NewGuid();
        _seeder = new PosCatalogSeeder(DbContext);
    }

    [Fact]
    public async Task Venta_ShouldBeRejected_WhenDiscountingWithoutPermission()
    {
        var (sucursal, empleado) = await _seeder.SeedSucursalAsync();
        CurrentUser.Sucursal = sucursal;
        CurrentUser.Empleado = empleado;
        var producto = await _seeder.SeedMedicamentoAsync("Con descuento");
        var lote = await _seeder.SeedLoteAsync(producto.Id, sucursal, 10m);
        var sesion = await _seeder.SeedSesionAbiertaAsync(sucursal, empleado);

        var result = await Sender.Send(new CreateVentaCommand(null, sesion.Id,
            [new CreateVentaDetailDto(lote.Id, 1m, DescuentoPorcentaje: 5m, DescuentoMotivo: "prueba")], [], EstadoVenta.Pendiente));

        _ = result.Error.Code.Should().Be("Venta.Descuento.NoPermitido");
        _ = (await DbContext.DetallesVenta.AsNoTracking().CountAsync(d => d.LoteId == lote.Id)).Should().Be(0);
    }

    [Fact]
    public async Task Venta_ShouldChargeTheDiscountedPrice_AndKeepTheListPrice()
    {
        CurrentUser.Admin = true;
        var (sucursal, empleado) = await _seeder.SeedSucursalAsync();
        CurrentUser.Sucursal = sucursal;
        CurrentUser.Empleado = empleado;
        var producto = await _seeder.SeedMedicamentoAsync("Con descuento admin");
        var lote = await _seeder.SeedLoteAsync(producto.Id, sucursal, 10m);
        var sesion = await _seeder.SeedSesionAbiertaAsync(sucursal, empleado);

        var result = await Sender.Send(new CreateVentaCommand(null, sesion.Id,
            [new CreateVentaDetailDto(lote.Id, 2m, DescuentoPorcentaje: 10m, DescuentoMotivo: "Cliente frecuente")], [], EstadoVenta.Pendiente));

        _ = result.IsSuccess.Should().BeTrue(result.Error.Code);
        var detalle = await DbContext.DetallesVenta.AsNoTracking().SingleAsync(d => d.LoteId == lote.Id);
        _ = detalle.PrecioLista.Should().Be(10m);
        _ = detalle.PrecioFijadoUnidad.Should().Be(9m);
        var reporte = await Sender.Send(new GetReporteDescuentosQuery(DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1)), DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1))));
        _ = reporte.IsSuccess.Should().BeTrue();
    }
}
