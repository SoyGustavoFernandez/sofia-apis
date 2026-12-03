using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Transferencias;
using SOFIA.Application.Transferencias.Commands.AceptarTransferencia;
using SOFIA.Application.Transferencias.Commands.CancelarTransferencia;
using SOFIA.Application.Transferencias.Commands.DespacharTransferencia;
using SOFIA.Application.Transferencias.Commands.RecibirTransferencia;
using SOFIA.Application.Transferencias.Commands.SolicitarTransferencia;
using SOFIA.Domain.Enums;
using SOFIA.IntegrationTests.Infrastructure;

namespace SOFIA.IntegrationTests.Transferencias;

// The whole request cycle against real SQL Server, ending with units that never arrived
public class TransferenciaFaltanteIntegrationTests : BaseIntegrationTest
{
    private readonly PosCatalogSeeder _seeder;

    // Every test runs in its own company
    public TransferenciaFaltanteIntegrationTests(SofiaWebAppFactory factory) : base(factory)
    {
        CurrentUser.Empresa = Guid.NewGuid();
        _seeder = new PosCatalogSeeder(DbContext);
    }

    private void Actuar((Guid SucursalId, Guid EmpleadoId) sede)
    {
        CurrentUser.Sucursal = sede.SucursalId;
        CurrentUser.Empleado = sede.EmpleadoId;
    }

    private async Task<decimal> StockAsync(Guid sucursalId, Guid loteId) =>
        await DbContext.LotesEnSucursal.AsNoTracking().Where(i => i.SucursalId == sucursalId && i.LoteId == loteId).Select(i => i.CantidadFisica).SingleOrDefaultAsync();

    [Theory]
    [InlineData(8, false)]
    [InlineData(0, false)]
    [InlineData(8, true)]
    public async Task CerrarDiferencia_ShouldReturnTheMissingUnitsToTheSendingBranch(int recibidas, bool enUnidadBase)
    {
        var origen = await _seeder.SeedSucursalAsync();
        var destino = await _seeder.SeedSucursalAsync();
        var medicamento = await _seeder.SeedMedicamentoAsync("Producto transferencia");
        var lote = await _seeder.SeedLoteAsync(medicamento.Id, origen.SucursalId, 20m);
        Guid? presentacionId = enUnidadBase ? null : (await _seeder.SeedPresentacionAsync(medicamento.Id, "Unidad", 1m, 10m)).Id;

        Actuar(destino);
        var pedido = await Sender.Send(new SolicitarTransferenciaCommand(origen.SucursalId, true, [new CantidadPresentacionDto(medicamento.Id, presentacionId, 10m)]));
        Actuar(origen);
        _ = (await Sender.Send(new AceptarTransferenciaCommand(pedido.Value, [new CantidadPresentacionDto(medicamento.Id, presentacionId, 10m)]))).IsSuccess.Should().BeTrue();
        _ = (await Sender.Send(new DespacharTransferenciaCommand(pedido.Value, [new LoteDespachoDto(lote.Id, 10m)]))).IsSuccess.Should().BeTrue();
        Actuar(destino);
        _ = (await Sender.Send(new RecibirTransferenciaCommand(pedido.Value, [new RecepcionLoteInputDto(lote.Id, recibidas)]))).IsSuccess.Should().BeTrue();
        var enTransito = await StockAsync(origen.SucursalId, lote.Id);
        Actuar(origen);
        var cierre = await Sender.Send(new CancelarTransferenciaCommand(pedido.Value, "No llegaron", true));

        _ = cierre.IsSuccess.Should().BeTrue();
        _ = enTransito.Should().Be(10m);
        _ = (await StockAsync(origen.SucursalId, lote.Id)).Should().Be(20m - recibidas);
        _ = (await StockAsync(destino.SucursalId, lote.Id)).Should().Be(recibidas);
        var estado = await DbContext.Transferencias.AsNoTracking().Where(t => t.Id == pedido.Value).Select(t => t.EstadoLogistico).SingleAsync();
        _ = estado.Should().Be(EstadoLogistico.Cerrada_Con_Diferencia);
    }
}
