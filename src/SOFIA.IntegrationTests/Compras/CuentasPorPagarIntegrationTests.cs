using MediatR;
using Microsoft.Extensions.DependencyInjection;
using SOFIA.Application.Compras.Commands;
using SOFIA.Application.Compras.Common;
using SOFIA.Application.Compras.Queries;
using SOFIA.Application.CuentasPorPagar;
using SOFIA.Application.POS.Common;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;
using SOFIA.IntegrationTests.Infrastructure;

namespace SOFIA.IntegrationTests.Compras;

public class CuentasPorPagarIntegrationTests : BaseIntegrationTest
{
    private readonly PosCatalogSeeder _seeder;

    public CuentasPorPagarIntegrationTests(SofiaWebAppFactory factory) : base(factory)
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

    // Receives 4 of 10 units at 2.50 from a supplier with 30 credit days
    private async Task<CuentaPorPagarDto> SeedDeudaAsync()
    {
        var (sucursal, empleado) = await _seeder.SeedSucursalAsync();
        CurrentUser.Empleado = empleado;
        var producto = await _seeder.SeedMedicamentoAsync("Producto deuda");
        var proveedor = ProveedorDistribuidor.Create($"Prov{Guid.NewGuid():N}"[..20], "20100000001", null, null).Value!;
        _ = proveedor.EstablecerDiasCredito(30);
        _ = DbContext.Proveedores.Add(proveedor);
        _ = await DbContext.SaveChangesAsync();

        var orden = (await EnviarAsync(new CrearOrdenCompraCommand(sucursal, proveedor.Id, null, null, [new LineaOrdenInput(producto.Id, null, 10m, 2.5m)]))).Value;
        _ = await EnviarAsync(new EnviarOrdenCompraCommand(orden));
        var linea = (await EnviarAsync(new GetOrdenCompraByIdQuery(orden))).Value!.Lineas.Single();
        var recibida = await EnviarAsync(new RecibirOrdenCompraCommand(orden, "F001-9",
            [new LineaRecepcionInput(linea.Id, 4m, "L-1", DateTimeOffset.UtcNow.AddYears(2))]));
        _ = recibida.IsSuccess.Should().BeTrue(recibida.Error.Code);

        return (await EnviarAsync(new GetCuentasPorPagarQuery())).Value!.Items.Should().ContainSingle().Subject;
    }

    [Fact]
    public async Task Reception_ShouldCreateThePayable_WithTheSupplierCreditDays()
    {
        var cuenta = await SeedDeudaAsync();

        _ = cuenta.Monto.Should().Be(10m);
        _ = cuenta.Saldo.Should().Be(10m);
        _ = cuenta.Documento.Should().Be("F001-9");
        _ = cuenta.FechaVencimiento.Should().Be(FechaLocal.Hoy().AddDays(30));
        _ = cuenta.Estado.Should().Be("Pendiente");
    }

    [Fact]
    public async Task Payments_ShouldLowerTheBalance_NeverExceedIt_AndBeVoidable()
    {
        var cuenta = await SeedDeudaAsync();
        RegistrarPagoProveedorCommand Pago(decimal monto)
        {
            return new(cuenta.Id, monto, FechaLocal.Hoy(), MetodoPago.Efectivo, null);
        }

        var parcial = await EnviarAsync(Pago(6m));
        var excedido = await EnviarAsync(Pago(5m));
        var trasParcial = (await EnviarAsync(new GetResumenPorPagarQuery())).Value!;
        _ = await EnviarAsync(new AnularPagoProveedorCommand(cuenta.Id, parcial.Value));
        var anulado = (await EnviarAsync(new GetCuentaPorPagarByIdQuery(cuenta.Id))).Value!;

        _ = excedido.Error.Code.Should().Be("CuentaPorPagar.Pago.Monto");
        _ = trasParcial.Saldo.Should().Be(4m);
        _ = anulado.Cuenta.Saldo.Should().Be(10m);
        _ = anulado.Pagos.Single().Anulado.Should().BeTrue();
    }

    [Fact]
    public async Task CashPaidFromTheDrawer_ShouldLowerTheExpectedCash_UntilVoided()
    {
        var cuenta = await SeedDeudaAsync();
        var sucursal = DbContext.CuentasPorPagar.Single(c => c.Id == cuenta.Id).SucursalId;
        RegistrarPagoProveedorCommand Pago(bool deCaja)
        {
            return new(cuenta.Id, 3m, FechaLocal.Hoy(), MetodoPago.Efectivo, null, deCaja);
        }

        var sinCaja = await EnviarAsync(Pago(true));
        var sesion = PosSesionCaja.Create(sucursal, CurrentUser.Empleado!.Value, DateTime.UtcNow, 5m).Value!;
        _ = DbContext.POSSesionesCaja.Add(sesion);
        _ = await DbContext.SaveChangesAsync();
        var deCaja = await EnviarAsync(Pago(true));
        var sinEfectivo = await EnviarAsync(Pago(true));
        _ = await EnviarAsync(Pago(false));
        var conPago = await ArqueoCajaCalculator.CalcularEfectivoEsperadoAsync(DbContext, sesion, CancellationToken.None);
        var detalle = (await EnviarAsync(new GetCuentaPorPagarByIdQuery(cuenta.Id))).Value!;
        _ = await EnviarAsync(new AnularPagoProveedorCommand(cuenta.Id, deCaja.Value));
        var anulado = await ArqueoCajaCalculator.CalcularEfectivoEsperadoAsync(DbContext, sesion, CancellationToken.None);

        _ = sinCaja.Error.Code.Should().Be("CuentaPorPagar.Pago.SinCaja");
        _ = sinEfectivo.Error.Code.Should().Be("CuentaPorPagar.Pago.SinEfectivo");
        _ = conPago.Should().Be(2m);
        _ = detalle.EfectivoCaja.Should().Be(2m);
        _ = detalle.Pagos.Count(p => p.DeCaja).Should().Be(1);
        _ = anulado.Should().Be(5m);
    }

    [Fact]
    public async Task Payables_ShouldBeInvisibleToOtherCompanies()
    {
        var cuenta = await SeedDeudaAsync();
        CurrentUser.Empresa = Guid.NewGuid();

        var ajena = await EnviarAsync(new GetCuentaPorPagarByIdQuery(cuenta.Id));

        _ = ajena.StatusCode.Should().Be(404);
    }
}
