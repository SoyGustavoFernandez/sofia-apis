using MediatR;
using Microsoft.Extensions.DependencyInjection;
using SOFIA.Application.Compras.Commands;
using SOFIA.Application.Compras.Queries;
using SOFIA.Application.Proveedores.Commands.RegistrarPrecioProveedor;
using SOFIA.Domain.Entities;
using SOFIA.IntegrationTests.Infrastructure;

namespace SOFIA.IntegrationTests.Compras;

public class ReposicionIntegrationTests : BaseIntegrationTest
{
    private readonly PosCatalogSeeder _seeder;

    public ReposicionIntegrationTests(SofiaWebAppFactory factory) : base(factory)
    {
        CurrentUser.Empresa = Guid.NewGuid();
        CurrentUser.Admin = true;
        _seeder = new PosCatalogSeeder(DbContext);
    }

    private async Task<T> EnviarAsync<T>(IRequest<T> request)
    {
        using var scope = Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ISender>().Send(request);
    }

    private async Task<(Guid Sucursal, Guid Producto, Guid Proveedor)> SeedAsync(decimal stock)
    {
        var (sucursal, empleado) = await _seeder.SeedSucursalAsync();
        CurrentUser.Empleado = empleado;
        var producto = await _seeder.SeedMedicamentoAsync("Producto bajo");
        _ = await _seeder.SeedLoteAsync(producto.Id, sucursal, stock);
        var proveedor = ProveedorDistribuidor.Create($"Prov{Guid.NewGuid():N}"[..20], "20100000001", null, null).Value!;
        _ = DbContext.Proveedores.Add(proveedor);
        _ = await DbContext.SaveChangesAsync();
        _ = await EnviarAsync(new RegistrarPrecioProveedorCommand(proveedor.Id, producto.Id, 2m, 0m));
        return (sucursal, producto.Id, proveedor.Id);
    }

    [Fact]
    public async Task PorReponer_ShouldUseTheDefaultMinimum_AndStopSuggestingOnceOrdered()
    {
        var (sucursal, producto, proveedor) = await SeedAsync(4m);

        var antes = (await EnviarAsync(new GetPorReponerQuery(sucursal))).Value!;
        var generados = await EnviarAsync(new GenerarPedidosCommand(sucursal, [producto]));
        var despues = (await EnviarAsync(new GetPorReponerQuery(sucursal))).Value!;
        var repetido = await EnviarAsync(new GenerarPedidosCommand(sucursal, [producto]));

        var fila = antes.Should().ContainSingle().Subject;
        _ = fila.Minimo.Should().Be(10m);
        _ = fila.CantidadSugerida.Should().Be(16m);
        _ = fila.ProveedorId.Should().Be(proveedor);
        _ = generados.Value.Should().ContainSingle();
        _ = despues.Should().BeEmpty();
        _ = repetido.Error.Code.Should().Be("Reposicion.SinProductos");
        var orden = (await EnviarAsync(new GetOrdenCompraByIdQuery(generados.Value![0]))).Value!;
        _ = orden.Estado.Should().Be("Borrador");
        _ = orden.Lineas.Single().Cantidad.Should().Be(16m);
    }

    [Fact]
    public async Task PorReponer_ShouldFollowTheMinimumOfTheBranch()
    {
        var (sucursal, producto, _) = await SeedAsync(40m);

        var sinMinimo = (await EnviarAsync(new GetPorReponerQuery(sucursal))).Value!;
        _ = await EnviarAsync(new GuardarStockMinimoCommand(sucursal, producto, 50m));
        var conMinimo = (await EnviarAsync(new GetPorReponerQuery(sucursal))).Value!;

        _ = sinMinimo.Should().BeEmpty();
        _ = conMinimo.Single().CantidadSugerida.Should().Be(60m);
    }
}
