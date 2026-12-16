using Microsoft.EntityFrameworkCore;
using SOFIA.Application.DIGEMID.Commands.AislarLoteCuarentena;
using SOFIA.Application.DIGEMID.Commands.ResolverCuarentena;
using SOFIA.Application.DIGEMID.Queries.GetCuarentena;
using SOFIA.Domain.Enums;
using SOFIA.IntegrationTests.Infrastructure;

namespace SOFIA.IntegrationTests.Inventarios;

public class ResolverCuarentenaIntegrationTests : BaseIntegrationTest
{
    private readonly PosCatalogSeeder _seeder;

    public ResolverCuarentenaIntegrationTests(SofiaWebAppFactory factory) : base(factory)
    {
        CurrentUser.Empresa = Guid.NewGuid();
        _seeder = new PosCatalogSeeder(DbContext);
    }

    [Fact]
    public async Task IsolateListAndDestroy_ShouldDiscountTheStockAndKeepTheAct()
    {
        var (sucursalId, empleadoId) = await _seeder.SeedSucursalAsync();
        var medicamento = await _seeder.SeedMedicamentoAsync("Amoxicilina cuarentena");
        var lote = await _seeder.SeedLoteAsync(medicamento.Id, sucursalId, 100m);
        DbContext.ChangeTracker.Clear();
        CurrentUser.Sucursal = sucursalId;
        CurrentUser.Empleado = empleadoId;

        var aislado = await Sender.Send(new AislarLoteCuarentenaCommand(lote.Id, 30m, "Alerta sanitaria"));
        _ = aislado.IsSuccess.Should().BeTrue(because: aislado.IsFailure ? aislado.Error.Message : "there is stock");
        var excedido = await Sender.Send(new AislarLoteCuarentenaCommand(lote.Id, 71m, "Alerta sanitaria"));
        _ = excedido.Error.Code.Should().Be("DigemidInventarioCuarentena.Cantidad.SinStock");

        var lista = await Sender.Send(new GetCuarentenaQuery(null, "Retenido", null, null, ProductoNombre: "Amoxicilina", EsDevolucion: false));
        var fila = lista.Value!.Items.Should().ContainSingle().Subject;
        _ = fila.NumeroLote.Should().Be(lote.NumeroLoteMfr);
        _ = fila.CantidadAislada.Should().Be(30m);
        _ = fila.SucursalNombre.Should().NotBeEmpty();

        DbContext.ChangeTracker.Clear();
        var resuelto = await Sender.Send(new ResolverCuarentenaCommand(
            [aislado.Value], EstadoResolucionCuarentena.Destruido,
            new ActaDestruccionDatos("ACTA-INT-1", "EcoResiduos SAC", null, DateTime.UtcNow, empleadoId)));

        _ = resuelto.IsSuccess.Should().BeTrue(because: resuelto.IsFailure ? resuelto.Error.Message : "the record is retained");
        DbContext.ChangeTracker.Clear();
        _ = (await DbContext.LotesEnSucursal.SingleAsync(i => i.LoteId == lote.Id)).CantidadFisica.Should().Be(70m);
        _ = (await DbContext.DIGEMIDActasDetalle.SingleAsync(d => d.RegistroCuarentenaId == aislado.Value)).CantidadDestruida.Should().Be(30m);
        var otraVez = await Sender.Send(new ResolverCuarentenaCommand([aislado.Value], EstadoResolucionCuarentena.Liberado, null));
        _ = otraVez.Error.Code.Should().Be("DigemidInventarioCuarentena.YaResuelto");
    }
}
