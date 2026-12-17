using SOFIA.Application.Auditoria.Queries.GetAuditoria;
using SOFIA.Application.Auditoria.Queries.GetAuditoriaById;
using SOFIA.Application.Common.Models;
using SOFIA.Domain.Entities;
using SOFIA.IntegrationTests.Infrastructure;

namespace SOFIA.IntegrationTests.Auditoria;

public class ConsultaAuditoriaIntegrationTests : BaseIntegrationTest
{
    private static readonly DateTime Base = new(2026, 12, 10, 15, 0, 0, DateTimeKind.Utc);
    private readonly PosCatalogSeeder _seeder;

    // Every test runs in its own company, so events seeded by other tests never count
    public ConsultaAuditoriaIntegrationTests(SofiaWebAppFactory factory) : base(factory)
    {
        CurrentUser.Empresa = Guid.NewGuid();
        _seeder = new PosCatalogSeeder(DbContext);
    }

    private async Task<AuditoriaEventoSeguridad> SeedEventoAsync(Guid empleadoId, string tipo, DateTime fecha, string? anterior = null, string? nuevo = null)
    {
        var evento = AuditoriaEventoSeguridad.Create(
            empleadoId, AuditTablas.Ventas, Guid.NewGuid(), tipo, anterior, nuevo, "10.0.0.1", fecha, CurrentUser.Empresa).Value!;
        _ = DbContext.AuditoriasEventosSeguridad.Add(evento);
        _ = await DbContext.SaveChangesAsync();
        return evento;
    }

    [Fact]
    public async Task Get_ShouldListNewestFirstWithTheEmployeeName_WhenEventsExist()
    {
        var (sucursalId, empleadoId) = await _seeder.SeedSucursalAsync();
        _ = await SeedEventoAsync(empleadoId, AuditEventos.VentaCrear, Base);
        _ = await SeedEventoAsync(empleadoId, AuditEventos.VentaAnular, Base.AddHours(1));
        _ = sucursalId;

        var result = await Sender.Send(new GetAuditoriaQuery());

        _ = result.IsSuccess.Should().BeTrue();
        _ = result.Value!.Items.Select(e => e.TipoAccion).Should().Equal(AuditEventos.VentaAnular, AuditEventos.VentaCrear);
        _ = result.Value.Items.Should().OnlyContain(e => e.EmpleadoNombre.Length > 0 && e.DireccionIp == "10.0.0.1");
    }

    [Fact]
    public async Task Get_ShouldNotShowEventsOfAnotherCompany()
    {
        var (_, empleadoId) = await _seeder.SeedSucursalAsync();
        _ = await SeedEventoAsync(empleadoId, AuditEventos.VentaCrear, Base);
        CurrentUser.Empresa = Guid.NewGuid();
        var (_, otroEmpleadoId) = await _seeder.SeedSucursalAsync();
        _ = await SeedEventoAsync(otroEmpleadoId, AuditEventos.CajaCerrar, Base);

        var result = await Sender.Send(new GetAuditoriaQuery());

        _ = result.Value!.Items.Should().ContainSingle().Which.TipoAccion.Should().Be(AuditEventos.CajaCerrar);
    }

    [Fact]
    public async Task Get_ShouldFilterByTypeEmployeeAndDateRange()
    {
        var (sucursalId, empleadoA) = await _seeder.SeedSucursalAsync();
        var empleadoB = await _seeder.SeedEmpleadoAsync(sucursalId);
        _ = await SeedEventoAsync(empleadoA, AuditEventos.VentaCrear, Base);
        _ = await SeedEventoAsync(empleadoA, AuditEventos.VentaAnular, Base.AddDays(1));
        _ = await SeedEventoAsync(empleadoB, AuditEventos.VentaAnular, Base.AddDays(2));

        var porTipo = await Sender.Send(new GetAuditoriaQuery { TipoAccion = AuditEventos.VentaAnular });
        var porEmpleado = await Sender.Send(new GetAuditoriaQuery { EmpleadoId = empleadoB });
        var porFecha = await Sender.Send(new GetAuditoriaQuery { FechaInicio = Base.AddHours(12), FechaFin = Base.AddDays(1).AddHours(12) });

        _ = porTipo.Value!.TotalCount.Should().Be(2);
        _ = porEmpleado.Value!.Items.Should().ContainSingle().Which.EmpleadoId.Should().Be(empleadoB);
        _ = porFecha.Value!.Items.Should().ContainSingle().Which.TipoAccion.Should().Be(AuditEventos.VentaAnular);
    }

    [Fact]
    public async Task Get_ShouldPageTheResults()
    {
        var (_, empleadoId) = await _seeder.SeedSucursalAsync();
        for (var i = 0; i < 3; i++)
        {
            _ = await SeedEventoAsync(empleadoId, AuditEventos.VentaCrear, Base.AddMinutes(i));
        }

        var result = await Sender.Send(new GetAuditoriaQuery { PageNumber = 2, PageSize = 2 });

        _ = result.Value!.TotalCount.Should().Be(3);
        _ = result.Value.Items.Should().ContainSingle();
    }

    [Fact]
    public async Task GetById_ShouldReturnThePayloads_WhenTheEventBelongsToTheCompany()
    {
        var (_, empleadoId) = await _seeder.SeedSucursalAsync();
        var evento = await SeedEventoAsync(empleadoId, AuditEventos.EmpresaActualizar, Base, /*lang=json,strict*/ "{\"a\":1}", /*lang=json,strict*/ "{\"a\":2}");

        var result = await Sender.Send(new GetAuditoriaByIdQuery(evento.Id));

        _ = result.IsSuccess.Should().BeTrue();
        _ = result.Value!.PayloadAnterior.Should().Be(/*lang=json,strict*/ "{\"a\":1}");
        _ = result.Value.PayloadNuevo.Should().Be(/*lang=json,strict*/ "{\"a\":2}");
        _ = result.Value.EmpleadoNombre.Should().NotBeEmpty();
    }

    [Fact]
    public async Task GetById_ShouldReturnNotFound_WhenTheEventBelongsToAnotherCompany()
    {
        var (_, empleadoId) = await _seeder.SeedSucursalAsync();
        var evento = await SeedEventoAsync(empleadoId, AuditEventos.VentaCrear, Base);
        CurrentUser.Empresa = Guid.NewGuid();

        var result = await Sender.Send(new GetAuditoriaByIdQuery(evento.Id));

        _ = result.IsFailure.Should().BeTrue();
        _ = result.StatusCode.Should().Be(404);
    }

    [Fact]
    public void Todos_ShouldListEveryEventTypeWithinTheColumnLength()
    {
        _ = AuditEventos.Todos.Should().Contain([AuditEventos.VentaAnular, AuditEventos.LoginFallido]).And.OnlyHaveUniqueItems();
        _ = AuditEventos.Todos.Should().OnlyContain(t => t.Length <= AuditoriaEventoSeguridad.TipoAccionMaxLength);
    }
}
