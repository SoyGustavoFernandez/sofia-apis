using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Ventas.Commands.CreateVenta;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;
using SOFIA.IntegrationTests.Infrastructure;

namespace SOFIA.IntegrationTests.Ventas;

// The dispensation count against real SQL Server: a fully returned sale gives the prescription back
public class DevolucionRecetaIntegrationTests : BaseIntegrationTest
{
    private readonly PosCatalogSeeder _seeder;

    public DevolucionRecetaIntegrationTests(SofiaWebAppFactory factory) : base(factory)
    {
        CurrentUser.Empresa = Guid.NewGuid();
        _seeder = new PosCatalogSeeder(DbContext);
    }

    [Fact]
    public async Task CreateVenta_ShouldGiveTheDispensationBack_OnlyWhenEverythingWasReturned()
    {
        var (sucursalId, empleadoId) = await _seeder.SeedSucursalAsync();
        var medicamento = await _seeder.SeedMedicamentoAsync("Clonazepam devolucion", CondicionVenta.RecetaRetenida);
        var lote = await _seeder.SeedLoteAsync(medicamento.Id, sucursalId, 100m);
        var sesion = await _seeder.SeedSesionAbiertaAsync(sucursalId, empleadoId);
        var paciente = PacienteCliente.Create(TipoDocumentoIdentidad.Dni, $"{Random.Shared.Next(10_000_000, 99_999_999)}", "Juan Perez", new DateOnly(1990, 1, 1), null).Value!;
        var profesional = ProfesionalSalud.Create($"CMP{Guid.NewGuid():N}"[..12], "Dra. Rios", null).Value!;
        _ = DbContext.Pacientes.Add(paciente);
        _ = DbContext.ProfesionalesSalud.Add(profesional);
        _ = await DbContext.SaveChangesAsync();
        var receta = RecetaMedica.Create(paciente.Id, profesional.Id, DateOnly.FromDateTime(DateTime.UtcNow), 0, null, "RE-1").Value!;
        _ = DbContext.Recetas.Add(receta);
        var venta = Venta.Create(sucursalId, empleadoId, paciente.Id, sesion.Id, [DetalleVenta.Create(lote.Id, 2m, 10m, 8m, receta.Id).Value!], EstadoVenta.Pendiente).Value!;
        _ = venta.RegistrarPagos([VentaPago.Create(MetodoPago.Efectivo, 20m, null, DateTime.UtcNow).Value!]);
        _ = DbContext.Ventas.Add(venta);
        _ = await DbContext.SaveChangesAsync();
        CurrentUser.Sucursal = sucursalId;
        CurrentUser.Empleado = empleadoId;
        var nueva = new CreateVentaCommand(paciente.Id, sesion.Id, [new CreateVentaDetailDto(lote.Id, 1m, receta.Id)], [], EstadoVenta.Pendiente);

        _ = await _seeder.SeedDevolucionAsync(venta, 1m, sesion.Id, 10m);
        DbContext.ChangeTracker.Clear();
        var parcial = await Sender.Send(nueva);

        _ = parcial.IsFailure.Should().BeTrue();
        _ = parcial.Error.Code.Should().Be("Venta.Receta.Agotada");

        DbContext.ChangeTracker.Clear();
        var vendida = await DbContext.Ventas.Include(v => v.Detalles).SingleAsync(v => v.Id == venta.Id);
        _ = await _seeder.SeedDevolucionAsync(vendida, 1m, sesion.Id, 10m);
        DbContext.ChangeTracker.Clear();
        var total = await Sender.Send(nueva);

        _ = total.IsSuccess.Should().BeTrue(because: total.IsFailure ? total.Error.Message : "everything was returned");
    }
}
