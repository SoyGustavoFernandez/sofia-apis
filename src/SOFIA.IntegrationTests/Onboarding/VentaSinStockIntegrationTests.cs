using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Inventarios.Queries.GetStockPorSucursal;
using SOFIA.Application.Medicamentos.Queries.GetMedicamentos;
using SOFIA.Application.Onboarding.Commands.RegistrarProductoSinStock;
using SOFIA.Application.Ventas.Commands.CreateVenta;
using SOFIA.Application.Ventas.Queries.GetLotesDisponiblesVenta;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;
using SOFIA.IntegrationTests.Infrastructure;

namespace SOFIA.IntegrationTests.Onboarding;

public class VentaSinStockIntegrationTests : BaseIntegrationTest
{
    private readonly PosCatalogSeeder _seeder;

    public VentaSinStockIntegrationTests(SofiaWebAppFactory factory) : base(factory)
    {
        CurrentUser.Empresa = Guid.NewGuid();
        CurrentUser.Admin = true;
        _seeder = new PosCatalogSeeder(DbContext);
    }

    private async Task<(Guid SucursalId, Guid EmpleadoId)> SeedSucursalAsync()
    {
        var (sucursalId, empleadoId) = await _seeder.SeedSucursalAsync();
        CurrentUser.Sucursal = sucursalId;
        CurrentUser.Empleado = empleadoId;
        return (sucursalId, empleadoId);
    }

    private async Task<RegistrarProductoSinStockCommand> ProductoAsync(CondicionVenta condicion = CondicionVenta.VentaLibreOTC)
    {
        // A company that signed up already has the unit; a seeded one does not
        var unidad = await DbContext.UnidadesMedida.FirstOrDefaultAsync(u => u.Codigo == "UND");
        if (unidad is null)
        {
            unidad = UnidadMedida.Create("UND", "Unidad").Value!;
            _ = DbContext.UnidadesMedida.Add(unidad);
            _ = await DbContext.SaveChangesAsync();
        }

        return new("37623", "Broncobiotic CL", "IQ Farma", unidad.Id, condicion, 12.5m);
    }

    private async Task<LoteDisponibleVentaDto?> LoteVendibleAsync(Guid productoId) =>
        (await Sender.Send(new GetLotesDisponiblesVentaQuery { ProductoId = productoId })).Value!.SingleOrDefault();

    [Fact]
    public async Task ProductoSinStock_ShouldBeSellable_WithoutShowingInTheInventory()
    {
        _ = await SeedSucursalAsync();

        var productoId = (await Sender.Send(await ProductoAsync())).Value;

        var lote = await LoteVendibleAsync(productoId);
        _ = lote!.SinControlStock.Should().BeTrue();
        _ = (await Sender.Send(new GetStockPorSucursalQuery())).Value!.Items.Should().BeEmpty();
        var busqueda = await Sender.Send(new GetMedicamentosQuery { IncluirStock = true, SoloStockVendibleEnMiSucursal = true });
        _ = busqueda.Value!.Items.Should().ContainSingle().Which.SinControlStock.Should().BeTrue();
    }

    // The whole point of the feature: sign up, add a product and charge it, with nothing else loaded
    [Fact]
    public async Task ProductoSinStock_ShouldBeChargedWithABoleta_RightAfterSigningUp()
    {
        CurrentUser.Empresa = null;
        var usuario = $"venta{Guid.NewGuid():N}"[..20];
        _ = (await Sender.Send(RegistroEmpresaBuilder.Nuevo(usuario))).IsSuccess.Should().BeTrue();
        var cuenta = await DbContext.Cuentas.IgnoreQueryFilters().AsNoTracking().SingleAsync(c => c.NombreUsuario == usuario);
        var empleado = await DbContext.Empleados.IgnoreQueryFilters().AsNoTracking().SingleAsync(e => e.Id == cuenta.EmpleadoId);
        CurrentUser.Empresa = cuenta.TenantId;
        CurrentUser.Sucursal = empleado.Sucursal_Base_ID;
        CurrentUser.Empleado = empleado.Id;
        var productoId = (await Sender.Send(await ProductoAsync())).Value;
        var lote = await LoteVendibleAsync(productoId);
        var sesion = await _seeder.SeedSesionAbiertaAsync(empleado.Sucursal_Base_ID, empleado.Id);

        var venta = await Sender.Send(new CreateVentaCommand(
            null, sesion.Id, [new CreateVentaDetailDto(lote!.LoteId, 3m)],
            [new CreateVentaPagoDto(MetodoPago.Efectivo, 37.5m, null)]));

        _ = venta.IsSuccess.Should().BeTrue(venta.IsFailure ? venta.Error.Code : string.Empty);
        _ = venta.Value!.Comprobante!.Numero.Should().Be("B001-00000001");
    }

    [Fact]
    public async Task ProductoSinStock_ShouldStopCoveringTheProduct_WhenARealLotIsRegistered()
    {
        var (sucursalId, _) = await SeedSucursalAsync();
        var productoId = (await Sender.Send(await ProductoAsync())).Value;

        var real = await _seeder.SeedLoteAsync(productoId, sucursalId, 7m);

        var lote = await LoteVendibleAsync(productoId);
        _ = lote!.LoteId.Should().Be(real.Id);
        _ = lote.SinControlStock.Should().BeFalse();
    }

    [Fact]
    public async Task ProductoSinStock_ShouldReuseTheProduct_WhenRegisteredTwice()
    {
        _ = await SeedSucursalAsync();
        var command = await ProductoAsync();
        var primero = await Sender.Send(command);

        var segundo = await Sender.Send(command);

        _ = segundo.Value.Should().Be(primero.Value);
        _ = (await DbContext.LotesInventario.CountAsync()).Should().Be(1);
        _ = (await DbContext.LotesEnSucursal.CountAsync()).Should().Be(1);
    }

    [Theory]
    [InlineData(CondicionVenta.RecetaRetenida)]
    [InlineData(CondicionVenta.Estupefaciente)]
    public async Task ProductoSinStock_ShouldBeRejected_WhenTheProductIsControlled(CondicionVenta condicion)
    {
        _ = await SeedSucursalAsync();
        var command = await ProductoAsync(condicion);

        var result = await Sender.Send(command);

        _ = result.IsFailure.Should().BeTrue();
        _ = (await DbContext.Medicamentos.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Registro_ShouldLeaveTheCompanyWithABoletaSeries()
    {
        var command = RegistroEmpresaBuilder.Nuevo($"serie{Guid.NewGuid():N}"[..20]);

        var result = await Sender.Send(command);

        _ = result.IsSuccess.Should().BeTrue();
        var empresa = await DbContext.Empresas.IgnoreQueryFilters().SingleAsync(e => e.Nombre == command.NombreEmpresa);
        var serie = await DbContext.SUNATSeriesFiscales.IgnoreQueryFilters().SingleAsync(s => s.TenantId == empresa.Id);
        _ = serie.PrefijoSerie.Should().Be("B001");
        _ = serie.TipoComprobante.Should().Be(TipoComprobante.Boleta);
    }
}
