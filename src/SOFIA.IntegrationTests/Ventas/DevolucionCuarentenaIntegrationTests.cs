using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Dashboard.Queries.GetDashboardCuarentena;
using SOFIA.Application.Devoluciones.Commands.ProcesarDevolucion;
using SOFIA.Application.Inventarios.Common;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;
using SOFIA.IntegrationTests.Infrastructure;

namespace SOFIA.IntegrationTests.Ventas;

// A return sent to quarantine against real SQL Server: the record is written after its return line and does not hold the lot
public class DevolucionCuarentenaIntegrationTests : BaseIntegrationTest
{
    private readonly PosCatalogSeeder _seeder;

    public DevolucionCuarentenaIntegrationTests(SofiaWebAppFactory factory) : base(factory)
    {
        CurrentUser.Empresa = Guid.NewGuid();
        _seeder = new PosCatalogSeeder(DbContext);
    }

    [Fact]
    public async Task ProcesarDevolucion_ToQuarantine_ShouldRecordTheReturnedUnitsAndKeepTheRestOfTheLotSellable()
    {
        var (sucursalId, empleadoId) = await _seeder.SeedSucursalAsync();
        var medicamento = await _seeder.SeedMedicamentoAsync("Paracetamol cuarentena");
        var lote = await _seeder.SeedLoteAsync(medicamento.Id, sucursalId, 100m);
        var sesion = await _seeder.SeedSesionAbiertaAsync(sucursalId, empleadoId);
        var venta = await _seeder.SeedVentaCobradaAsync(sucursalId, empleadoId, lote.Id, 30m, [(MetodoPago.Efectivo, 300m)], sesion.Id);

        var serieBoleta = SunatSerieFiscal.Create(sucursalId, TipoComprobante.Boleta, "B001", 1, SunatSerieFiscal.EstadoActiva).Value!;
        var serieNc = SunatSerieFiscal.Create(sucursalId, TipoComprobante.NotaCredito, "BC01", 1, SunatSerieFiscal.EstadoActiva).Value!;
        DbContext.SUNATSeriesFiscales.AddRange(serieBoleta, serieNc);
        _ = DbContext.SUNATComprobantesEmitidos.Add(SunatComprobanteEmitido.Create(
            venta.Id, serieBoleta.Id, 1, "1", "12345678", "CLIENTE TEST",
            300m, 0, 0, 300m, null, EstadoComprobanteSunat.NoEnviado, null, null, null).Value!);
        _ = await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();
        CurrentUser.Sucursal = sucursalId;
        CurrentUser.Empleado = empleadoId;

        var lineaId = venta.Detalles.Single().Id;
        var result = await Sender.Send(new ProcesarDevolucionCommand(
            venta.Id, "07", "Cajas dañadas", [new DevolucionDetalleDto(lineaId, 30m, DestinoDevolucion.Cuarentena_DIGEMID)]));

        _ = result.IsSuccess.Should().BeTrue(because: result.IsFailure ? result.Error.Message : "the return is valid");
        DbContext.ChangeTracker.Clear();
        var registro = await DbContext.DigemidInventarioCuarentena.SingleAsync(q => q.LoteId == lote.Id);
        _ = registro.CantidadAislada.Should().Be(30m);
        _ = registro.DetalleDevId.Should().NotBeNull();
        _ = registro.SucursalId.Should().Be(sucursalId);
        _ = registro.EstadoResolucion.Should().Be(EstadoResolucionCuarentena.Retenido);
        _ = (await CuarentenaLote.EstaRetenidoAsync(DbContext, lote.Id, CancellationToken.None)).Should().BeFalse();
        var vendible = await DbContext.LotesEnSucursal
            .WhereVendibleEnSucursal(DbContext.DigemidInventarioCuarentena, sucursalId, DateTimeOffset.UtcNow)
            .AnyAsync(i => i.LoteId == lote.Id);
        _ = vendible.Should().BeTrue();
        var tarjeta = await Sender.Send(new GetDashboardCuarentenaQuery());
        _ = tarjeta.Value!.LotesRetenidos.Should().Be(0, because: "the card counts lots that cannot be sold");
    }
}
