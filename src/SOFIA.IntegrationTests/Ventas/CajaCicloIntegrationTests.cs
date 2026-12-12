using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SOFIA.Application.POS.Commands.CerrarCaja;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;
using SOFIA.Infrastructure.Persistence;
using SOFIA.IntegrationTests.Infrastructure;

namespace SOFIA.IntegrationTests.Ventas;

// A whole cash day and the fiscal counter against real SQL Server, which the mocked handler tests cannot prove
public class CajaCicloIntegrationTests : BaseIntegrationTest
{
    private readonly PosCatalogSeeder _seeder;

    public CajaCicloIntegrationTests(SofiaWebAppFactory factory) : base(factory)
    {
        CurrentUser.Empresa = Guid.NewGuid();
        _seeder = new PosCatalogSeeder(DbContext);
    }

    [Fact]
    public async Task CerrarCaja_ShouldCountOnlyTheCashOfTheDay_AndRejectASecondClose()
    {
        var (sucursalId, cajeroId) = await _seeder.SeedSucursalAsync();
        var medicamento = await _seeder.SeedMedicamentoAsync("Producto ciclo de caja");
        var lote = await _seeder.SeedLoteAsync(medicamento.Id, sucursalId, 500m);
        var sesion = await _seeder.SeedSesionAbiertaAsync(sucursalId, cajeroId, 100m);
        _ = await _seeder.SeedVentaCobradaAsync(sucursalId, cajeroId, lote.Id, 1m, [(MetodoPago.Efectivo, 20m)], sesion.Id); // 20 in, 10 change out
        _ = await _seeder.SeedVentaCobradaAsync(sucursalId, cajeroId, lote.Id, 1m, [(MetodoPago.Efectivo, 10m)], sesion.Id);
        _ = await _seeder.SeedVentaCobradaAsync(sucursalId, cajeroId, lote.Id, 1m, [(MetodoPago.Tarjeta, 10m)], sesion.Id);
        CurrentUser.Sucursal = sucursalId;
        CurrentUser.Empleado = cajeroId;

        var cierre = await Sender.Send(new CerrarCajaCommand(sesion.Id, 115m));

        _ = cierre.IsSuccess.Should().BeTrue();
        var cerrada = await DbContext.POSSesionesCaja.AsNoTracking().SingleAsync(s => s.Id == sesion.Id);
        _ = cerrada.EstadoSesion.Should().Be(EstadoSesion.Cerrada);
        _ = cerrada.MontoCierreCalculado.Should().Be(120m, because: "opening 100 plus 10 and 10 of net cash, the card sale never touches the drawer");
        _ = cerrada.MontoCierreDeclarado.Should().Be(115m);
        _ = cerrada.DiferenciaArqueo.Should().Be(-5m);

        var segundo = await Sender.Send(new CerrarCajaCommand(sesion.Id, 120m));

        _ = segundo.IsFailure.Should().BeTrue();
        var intacta = await DbContext.POSSesionesCaja.AsNoTracking().SingleAsync(s => s.Id == sesion.Id);
        _ = intacta.MontoCierreDeclarado.Should().Be(115m, because: "a closed session keeps its first count");
    }

    [Fact]
    public async Task IncrementarCorrelativoSunat_ShouldHandOutDistinctConsecutiveNumbers_WhenManyRequestsRunAtOnce()
    {
        var (sucursalId, _) = await _seeder.SeedSucursalAsync();
        var serie = SunatSerieFiscal.Create(sucursalId, TipoComprobante.Boleta, "B901", 0, SunatSerieFiscal.EstadoActiva).Value!;
        _ = DbContext.SUNATSeriesFiscales.Add(serie);
        _ = await DbContext.SaveChangesAsync();

        var numeros = await Task.WhenAll(Enumerable.Range(0, 12).Select(async _ =>
        {
            using var scope = Factory.CreateTestScope();
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            return await context.IncrementarCorrelativoSunatAsync(serie.Id, CancellationToken.None);
        }));

        _ = numeros.Order().Should().Equal(Enumerable.Range(1, 12), because: "the counter is incremented atomically in one UPDATE");
    }
}
