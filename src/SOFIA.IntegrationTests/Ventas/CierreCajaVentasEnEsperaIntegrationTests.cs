using Microsoft.EntityFrameworkCore;
using SOFIA.Application.POS.Commands.CerrarCaja;
using SOFIA.Application.POS.Queries.GetSesionById;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;
using SOFIA.IntegrationTests.Infrastructure;

namespace SOFIA.IntegrationTests.Ventas;

// Closing the till against real SQL Server: parked sales are counted, voided and restocked
public class CierreCajaVentasEnEsperaIntegrationTests : BaseIntegrationTest
{
    private readonly PosCatalogSeeder _seeder;

    public CierreCajaVentasEnEsperaIntegrationTests(SofiaWebAppFactory factory) : base(factory)
    {
        CurrentUser.Empresa = Guid.NewGuid();
        _seeder = new PosCatalogSeeder(DbContext);
    }

    [Fact]
    public async Task CerrarCaja_ShouldVoidTheParkedSalesAndPutTheirStockBack()
    {
        var (sucursalId, empleadoId) = await _seeder.SeedSucursalAsync();
        var medicamento = await _seeder.SeedMedicamentoAsync("Paracetamol en espera");
        var lote = await _seeder.SeedLoteAsync(medicamento.Id, sucursalId, 90m);
        var sesion = await _seeder.SeedSesionAbiertaAsync(sucursalId, empleadoId);
        foreach (var cantidad in new[] { 4m, 6m })
        {
            _ = DbContext.Ventas.Add(Venta.Create(sucursalId, empleadoId, null, sesion.Id, [DetalleVenta.Create(lote.Id, cantidad, 10m, 8m).Value!], EstadoVenta.Pendiente).Value!);
        }

        _ = await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();
        CurrentUser.Sucursal = sucursalId;
        CurrentUser.Empleado = empleadoId;

        var antes = await Sender.Send(new GetSesionByIdQuery(sesion.Id));
        var cierre = await Sender.Send(new CerrarCajaCommand(sesion.Id, 100m));

        _ = antes.Value!.VentasEnEspera.Should().Be(2);
        _ = cierre.IsSuccess.Should().BeTrue(because: cierre.IsFailure ? cierre.Error.Message : "the till can be closed");
        DbContext.ChangeTracker.Clear();
        _ = (await DbContext.Ventas.CountAsync(v => v.SesionId == sesion.Id && v.Estado == EstadoVenta.Anulada)).Should().Be(2);
        _ = (await DbContext.LotesEnSucursal.SingleAsync(i => i.LoteId == lote.Id)).CantidadFisica.Should().Be(100m);
        _ = (await Sender.Send(new GetSesionByIdQuery(sesion.Id))).Value!.VentasEnEspera.Should().Be(0);
    }
}
