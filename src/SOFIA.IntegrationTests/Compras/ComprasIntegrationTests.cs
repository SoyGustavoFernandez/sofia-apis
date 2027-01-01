using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SOFIA.Application.Compras.Commands;
using SOFIA.Application.Compras.Common;
using SOFIA.Application.Compras.Queries;
using SOFIA.Application.Proveedores.Commands.DeleteProveedor;
using SOFIA.Application.Proveedores.Commands.RegistrarPrecioProveedor;
using SOFIA.Application.Proveedores.Queries.GetProveedorById;
using SOFIA.Domain.Entities;
using SOFIA.IntegrationTests.Infrastructure;

namespace SOFIA.IntegrationTests.Compras;

// Purchase orders end to end against real SQL Server: numbering, PDF, reception into stock, scoring and suggestions
public class ComprasIntegrationTests : BaseIntegrationTest
{
    private static readonly DateTimeOffset Vence = new(DateTime.UtcNow.Year + 2, 6, 30, 0, 0, 0, TimeSpan.FromHours(-5));

    private readonly PosCatalogSeeder _seeder;

    public ComprasIntegrationTests(SofiaWebAppFactory factory) : base(factory)
    {
        CurrentUser.Empresa = Guid.NewGuid();
        CurrentUser.Admin = true;
        _seeder = new PosCatalogSeeder(DbContext);
    }

    // One scope per command, like one request each
    private async Task<T> EnviarAsync<T>(IRequest<T> request)
    {
        using var scope = Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ISender>().Send(request);
    }

    private async Task<Guid> SeedSucursalAsync()
    {
        var (sucursalId, empleadoId) = await _seeder.SeedSucursalAsync();
        CurrentUser.Empleado = empleadoId;
        return sucursalId;
    }

    private async Task<ProveedorDistribuidor> SeedProveedorAsync()
    {
        var proveedor = ProveedorDistribuidor.Create($"Prov{Guid.NewGuid():N}"[..20], $"20{Random.Shared.NextInt64(100_000_000, 999_999_999)}", null, null).Value!;
        _ = DbContext.Proveedores.Add(proveedor);
        _ = await DbContext.SaveChangesAsync();
        return proveedor;
    }

    private async Task<OrdenCompraDto> OrdenAsync(Guid id) => (await EnviarAsync(new GetOrdenCompraByIdQuery(id))).Value!;

    private async Task<Guid> CrearEnviadaAsync(Guid sucursalId, Guid proveedorId, Guid productoId, decimal cantidad)
    {
        var creada = await EnviarAsync(new CrearOrdenCompraCommand(sucursalId, proveedorId, null, null, [new LineaOrdenInput(productoId, null, cantidad)]));
        _ = creada.IsSuccess.Should().BeTrue(creada.Error.Code);
        _ = (await EnviarAsync(new EnviarOrdenCompraCommand(creada.Value))).IsSuccess.Should().BeTrue();
        return creada.Value;
    }

    private async Task<RecibirOrdenCompraCommand> RecepcionAsync(Guid ordenId, decimal cantidad, string lote = "L-001", DateTimeOffset? vence = null)
    {
        var linea = (await OrdenAsync(ordenId)).Lineas.Single();
        return new RecibirOrdenCompraCommand(ordenId, "F001-1", [new LineaRecepcionInput(linea.Id, cantidad, lote, vence ?? Vence)]);
    }

    private Task<decimal> StockAsync(Guid sucursalId) =>
        DbContext.LotesEnSucursal.AsNoTracking().Where(x => x.SucursalId == sucursalId).SumAsync(x => x.CantidadFisica);

    private async Task<ProveedorDto> ProveedorAsync(Guid id) => (await EnviarAsync(new GetProveedorByIdQuery(id))).Value!;

    [Fact]
    public async Task Crear_ShouldNumberPerCompanyAndProposeTheCurrentSupplierCost()
    {
        var sucursal = await SeedSucursalAsync();
        var proveedor = await SeedProveedorAsync();
        var producto = await _seeder.SeedMedicamentoAsync("Amoxicilina");
        _ = await EnviarAsync(new RegistrarPrecioProveedorCommand(proveedor.Id, producto.Id, 2.5m, 0m));

        var primera = await CrearEnviadaAsync(sucursal, proveedor.Id, producto.Id, 10m);
        var segunda = await CrearEnviadaAsync(sucursal, proveedor.Id, producto.Id, 1m);

        var orden = await OrdenAsync(primera);
        _ = orden.Numero.Should().Be("OC-000001");
        _ = (await OrdenAsync(segunda)).Numero.Should().Be("OC-000002");
        _ = orden.TotalEsperado.Should().Be(25m);
        var lista = await EnviarAsync(new GetOrdenesCompraQuery());
        _ = lista.Value!.Items.Select(o => o.Numero).Should().Equal("OC-000002", "OC-000001");
    }

    [Fact]
    public async Task Editar_ShouldReplaceTheLinesOfADraft_AndBeRejectedOnceSent()
    {
        var sucursal = await SeedSucursalAsync();
        var proveedor = await SeedProveedorAsync();
        var a = await _seeder.SeedMedicamentoAsync("Producto A");
        var b = await _seeder.SeedMedicamentoAsync("Producto B");
        var id = (await EnviarAsync(new CrearOrdenCompraCommand(sucursal, proveedor.Id, null, null, [new LineaOrdenInput(a.Id, null, 5m)]))).Value;

        var editada = await EnviarAsync(new EditarOrdenCompraCommand(id, sucursal, proveedor.Id, null, "urgente", [new LineaOrdenInput(b.Id, null, 7m, 3m)]));
        _ = await EnviarAsync(new EnviarOrdenCompraCommand(id));
        var tarde = await EnviarAsync(new EditarOrdenCompraCommand(id, sucursal, proveedor.Id, null, null, [new LineaOrdenInput(a.Id, null, 1m)]));

        _ = editada.IsSuccess.Should().BeTrue(editada.Error.Code);
        _ = tarde.Error.Code.Should().Be("OrdenCompra.Estado.Invalido");
        var orden = await OrdenAsync(id);
        var linea = orden.Lineas.Should().ContainSingle().Subject;
        _ = linea.ProductoNombre.Should().Be("Producto B");
        _ = linea.Cantidad.Should().Be(7m);
        _ = orden.Notas.Should().Be("urgente");
    }

    [Fact]
    public async Task Pdf_ShouldBeGeneratedForTheOrder()
    {
        var sucursal = await SeedSucursalAsync();
        var proveedor = await SeedProveedorAsync();
        var producto = await _seeder.SeedMedicamentoAsync("Paracetamol 500 mg");
        var id = await CrearEnviadaAsync(sucursal, proveedor.Id, producto.Id, 20m);

        var pdf = await EnviarAsync(new GetOrdenCompraPdfQuery(id));

        _ = pdf.Value!.Nombre.Should().Be("OC-000001.pdf");
        _ = System.Text.Encoding.ASCII.GetString(pdf.Value.Contenido, 0, 4).Should().Be("%PDF");
    }

    [Fact]
    public async Task Recibir_ShouldAddStockAcrossPartialReceptions_AndScoreOnlyWhenComplete()
    {
        var sucursal = await SeedSucursalAsync();
        var proveedor = await SeedProveedorAsync();
        var producto = await _seeder.SeedMedicamentoAsync("Ibuprofeno");
        var id = await CrearEnviadaAsync(sucursal, proveedor.Id, producto.Id, 10m);

        var parcial = await EnviarAsync(await RecepcionAsync(id, 4m));
        _ = parcial.IsSuccess.Should().BeTrue(parcial.Error.Code);
        _ = (await OrdenAsync(id)).Estado.Should().Be("RecibidaParcial");
        _ = (await ProveedorAsync(proveedor.Id)).TieneHistorial.Should().BeFalse();

        var resto = await EnviarAsync(await RecepcionAsync(id, 6m));

        _ = resto.IsSuccess.Should().BeTrue(resto.Error.Code);
        _ = (await StockAsync(sucursal)).Should().Be(10m);
        var orden = await OrdenAsync(id);
        _ = orden.Estado.Should().Be("Recibida");
        _ = orden.Recepciones.Should().HaveCount(2);
        var actual = await ProveedorAsync(proveedor.Id);
        _ = actual.TieneHistorial.Should().BeTrue();
        _ = actual.TasaCumplimiento.Should().Be(100m);
    }

    [Fact]
    public async Task Cerrar_ShouldLowerTheScore_AndTheSuggestionShouldPreferTheCompliantSupplier()
    {
        var sucursal = await SeedSucursalAsync();
        var cumple = await SeedProveedorAsync();
        var falla = await SeedProveedorAsync();
        var nuevo = await SeedProveedorAsync();
        var producto = await _seeder.SeedMedicamentoAsync("Loratadina");
        // The one that fails and the new one are cheaper, so only the score can put the compliant one first
        _ = await EnviarAsync(new RegistrarPrecioProveedorCommand(cumple.Id, producto.Id, 3m, 0m));
        _ = await EnviarAsync(new RegistrarPrecioProveedorCommand(falla.Id, producto.Id, 2m, 0m));
        _ = await EnviarAsync(new RegistrarPrecioProveedorCommand(nuevo.Id, producto.Id, 1m, 0m));

        var completa = await CrearEnviadaAsync(sucursal, cumple.Id, producto.Id, 100m);
        _ = await EnviarAsync(await RecepcionAsync(completa, 100m));
        var corta = await CrearEnviadaAsync(sucursal, falla.Id, producto.Id, 100m);
        _ = await EnviarAsync(await RecepcionAsync(corta, 99m));
        var cierre = await EnviarAsync(new CerrarOrdenCompraCommand(corta));

        _ = cierre.IsSuccess.Should().BeTrue(cierre.Error.Code);
        _ = (await ProveedorAsync(falla.Id)).TasaCumplimiento.Should().Be(99m);
        var sugerencias = await EnviarAsync(new GetSugerenciasProveedorQuery([producto.Id]));
        var proveedores = sugerencias.Value!.Single().Proveedores;
        _ = proveedores.Select(p => p.ProveedorId).Should().Equal(cumple.Id, falla.Id, nuevo.Id);
        _ = proveedores.Select(p => p.Cumplimiento).Should().Equal(100m, 99m, null);
    }

    [Fact]
    public async Task Recibir_ShouldChangeNothing_WhenOneLineIsRejected()
    {
        var sucursal = await SeedSucursalAsync();
        var proveedor = await SeedProveedorAsync();
        var producto = await _seeder.SeedMedicamentoAsync("Cetirizina");
        var id = await CrearEnviadaAsync(sucursal, proveedor.Id, producto.Id, 10m);
        var linea = (await OrdenAsync(id)).Lineas.Single();

        var result = await EnviarAsync(new RecibirOrdenCompraCommand(id, null,
        [
            new LineaRecepcionInput(linea.Id, 5m, "BUENO", Vence),
            new LineaRecepcionInput(linea.Id, 5m, "VENCIDO", DateTimeOffset.UtcNow.AddYears(-1))
        ]));

        _ = result.IsSuccess.Should().BeFalse();
        _ = (await StockAsync(sucursal)).Should().Be(0m);
        _ = (await DbContext.LotesInventario.AsNoTracking().CountAsync(l => l.ProductoId == producto.Id)).Should().Be(0);
        _ = (await OrdenAsync(id)).Estado.Should().Be("Enviada");
    }

    [Fact]
    public async Task Recibir_ShouldRejectAnExistingLotWithAnotherExpiry()
    {
        var sucursal = await SeedSucursalAsync();
        var proveedor = await SeedProveedorAsync();
        var producto = await _seeder.SeedMedicamentoAsync("Omeprazol");
        var id = await CrearEnviadaAsync(sucursal, proveedor.Id, producto.Id, 10m);
        _ = await EnviarAsync(await RecepcionAsync(id, 2m));

        var result = await EnviarAsync(await RecepcionAsync(id, 2m, vence: Vence.AddDays(30)));

        _ = result.Error.Code.Should().Be("OrdenCompra.Lote.CaducidadDistinta");
        _ = (await StockAsync(sucursal)).Should().Be(2m);
    }

    [Fact]
    public async Task Recibir_ShouldNotDoubleTheStock_WhenSentTwiceAtOnce()
    {
        var sucursal = await SeedSucursalAsync();
        var proveedor = await SeedProveedorAsync();
        var producto = await _seeder.SeedMedicamentoAsync("Metformina");
        var id = await CrearEnviadaAsync(sucursal, proveedor.Id, producto.Id, 10m);
        var recepcion = await RecepcionAsync(id, 10m);

        async Task<bool> IntentarAsync()
        {
            try
            {
                return (await EnviarAsync(recepcion)).IsSuccess;
            }
            catch (Exception ex) when (ex is DbUpdateException or Microsoft.Data.SqlClient.SqlException or InvalidOperationException)
            {
                return false;
            }
        }

        var resultados = await Task.WhenAll(Task.Run(IntentarAsync), Task.Run(IntentarAsync));

        _ = resultados.Count(ok => ok).Should().Be(1);
        _ = (await StockAsync(sucursal)).Should().Be(10m);
    }

    [Fact]
    public async Task Orders_ShouldBeInvisibleToOtherCompaniesAndBranches()
    {
        var sucursal = await SeedSucursalAsync();
        var proveedor = await SeedProveedorAsync();
        var producto = await _seeder.SeedMedicamentoAsync("Naproxeno");
        var id = await CrearEnviadaAsync(sucursal, proveedor.Id, producto.Id, 1m);
        var empresa = CurrentUser.Empresa;

        CurrentUser.Admin = false;
        var sinSucursal = await EnviarAsync(new GetOrdenCompraByIdQuery(id));
        CurrentUser.Admin = true;
        CurrentUser.Empresa = Guid.NewGuid();
        var otraEmpresa = await EnviarAsync(new GetOrdenCompraByIdQuery(id));
        CurrentUser.Empresa = empresa;

        _ = sinSucursal.StatusCode.Should().Be(403);
        _ = otraEmpresa.StatusCode.Should().Be(404);
    }

    [Fact]
    public async Task DeleteProveedor_ShouldBeBlocked_WhenItHasOrders()
    {
        var sucursal = await SeedSucursalAsync();
        var proveedor = await SeedProveedorAsync();
        var producto = await _seeder.SeedMedicamentoAsync("Diclofenaco");
        _ = await CrearEnviadaAsync(sucursal, proveedor.Id, producto.Id, 1m);

        var result = await EnviarAsync(new DeleteProveedorCommand(proveedor.Id));

        _ = result.Error.Code.Should().Be("Proveedor.InUse");
    }
}
