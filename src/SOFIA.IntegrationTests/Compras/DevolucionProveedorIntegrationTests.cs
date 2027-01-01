using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SOFIA.Application.Compras.Commands;
using SOFIA.Application.Compras.Common;
using SOFIA.Application.Compras.Queries;
using SOFIA.Application.CuentasPorPagar;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;
using SOFIA.IntegrationTests.Infrastructure;

namespace SOFIA.IntegrationTests.Compras;

public class DevolucionProveedorIntegrationTests : BaseIntegrationTest
{
    private readonly PosCatalogSeeder _seeder;

    public DevolucionProveedorIntegrationTests(SofiaWebAppFactory factory) : base(factory)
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

    // An order of 10 units at 2.00, fully received
    private async Task<(Guid Orden, Guid Sucursal, DevolvibleDto Linea)> SeedRecibidaAsync()
    {
        var (sucursal, empleado) = await _seeder.SeedSucursalAsync();
        CurrentUser.Empleado = empleado;
        var producto = await _seeder.SeedMedicamentoAsync("Producto devuelto");
        var proveedor = ProveedorDistribuidor.Create($"Prov{Guid.NewGuid():N}"[..20], "20100000001", null, null).Value!;
        _ = DbContext.Proveedores.Add(proveedor);
        _ = await DbContext.SaveChangesAsync();

        var orden = (await EnviarAsync(new CrearOrdenCompraCommand(sucursal, proveedor.Id, null, null, [new LineaOrdenInput(producto.Id, null, 10m, 2m)]))).Value;
        _ = await EnviarAsync(new EnviarOrdenCompraCommand(orden));
        var linea = (await EnviarAsync(new GetOrdenCompraByIdQuery(orden))).Value!.Lineas.Single();
        _ = await EnviarAsync(new RecibirOrdenCompraCommand(orden, "F1", [new LineaRecepcionInput(linea.Id, 10m, "DEV-1", DateTimeOffset.UtcNow.AddYears(2))]));

        var devolvible = (await EnviarAsync(new GetDevolucionesDeOrdenQuery(orden))).Value!.Devolvibles.Single();
        return (orden, sucursal, devolvible);
    }

    private Task<decimal> StockAsync(Guid sucursal) =>
        DbContext.LotesEnSucursal.AsNoTracking().Where(x => x.SucursalId == sucursal).SumAsync(x => x.CantidadFisica);

    private static DevolverAProveedorCommand Devolver(Guid orden, DevolvibleDto linea, decimal cantidad) =>
        new(orden, MotivoDevolucionProveedor.Danado, null, [new LineaDevolucionInput(linea.RecepcionDetalleId, cantidad)]);

    [Fact]
    public async Task Return_ShouldTakeStock_LowerTheDebt_AndNeverExceedWhatArrived()
    {
        var (orden, sucursal, linea) = await SeedRecibidaAsync();

        var devuelta = await EnviarAsync(Devolver(orden, linea, 3m));
        var excedida = await EnviarAsync(Devolver(orden, linea, 8m));

        _ = devuelta.IsSuccess.Should().BeTrue(devuelta.Error.Code);
        _ = excedida.Error.Code.Should().Be("DevolucionProveedor.Cantidad");
        _ = (await StockAsync(sucursal)).Should().Be(7m);
        var cuenta = (await EnviarAsync(new GetCuentasPorPagarQuery())).Value!.Items.Single();
        _ = cuenta.MontoAcreditado.Should().Be(6m);
        _ = cuenta.Saldo.Should().Be(14m);
        var pdf = await EnviarAsync(new GetDevolucionProveedorPdfQuery(devuelta.Value));
        _ = pdf.Value!.Contenido.Should().NotBeEmpty();
    }

    [Fact]
    public async Task Return_ShouldKeepACredit_WhenTheDebtWasAlreadyPaid()
    {
        var (orden, _, linea) = await SeedRecibidaAsync();
        var cuenta = (await EnviarAsync(new GetCuentasPorPagarQuery())).Value!.Items.Single();
        _ = await EnviarAsync(new RegistrarPagoProveedorCommand(cuenta.Id, 20m, FechaLocal.Hoy(), MetodoPago.Efectivo, null));

        _ = await EnviarAsync(Devolver(orden, linea, 2m));

        _ = (await EnviarAsync(new GetResumenPorPagarQuery())).Value!.SaldoFavor.Should().Be(4m);
    }
}
