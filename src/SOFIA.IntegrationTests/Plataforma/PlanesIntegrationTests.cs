using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Empresas;
using SOFIA.Application.Empresas.Queries.GetEmpresaById;
using SOFIA.Application.Empresas.Commands.ActivarSuscripcionEmpresa;
using SOFIA.Application.Security.Commands.Cuentas.UpdateCuenta;
using SOFIA.Application.Security.Commands.Register;
using SOFIA.Application.Sucursales.Commands.CargaMasivaSucursales;
using SOFIA.Application.Sucursales.Commands.CreateSucursal;
using SOFIA.Domain.Entities;
using SOFIA.IntegrationTests.Infrastructure;

namespace SOFIA.IntegrationTests.Plataforma;

public class PlanesIntegrationTests(SofiaWebAppFactory factory) : BaseIntegrationTest(factory)
{
    // Signs up a company through the real command and leaves the test user inside it
    private async Task<Empresa> RegistrarAsync(string? plan)
    {
        var usuario = $"plan{Guid.NewGuid():N}"[..20];
        CurrentUser.Empresa = null;
        var alta = await Sender.Send(RegistroEmpresaBuilder.Nuevo(usuario) with { Plan = plan });
        _ = alta.IsSuccess.Should().BeTrue();

        var cuenta = await DbContext.Cuentas.IgnoreQueryFilters().AsNoTracking().SingleAsync(c => c.NombreUsuario == usuario);
        CurrentUser.Empresa = cuenta.TenantId;
        return await DbContext.Empresas.AsNoTracking().SingleAsync(e => e.Id == cuenta.TenantId);
    }

    private async Task ActivarAsync(Empresa empresa, PlanSuscripcion plan)
    {
        CurrentUser.EsAdminPlataforma = true;
        var result = await Sender.Send(new ActivarSuscripcionEmpresaCommand
        {
            Id = empresa.Id,
            FechaVencimiento = DateTimeOffset.UtcNow.AddDays(30),
            Plan = plan
        });
        CurrentUser.EsAdminPlataforma = false;
        _ = result.IsSuccess.Should().BeTrue();
    }

    private static string Licencia() => $"L{Guid.NewGuid():N}"[..12];

    private static CreateSucursalCommand NuevaSucursal() =>
        new() { Nombre = "Sede Norte", DireccionFisica = "Av. Test 123", NumeroLicencia = Licencia() };

    [Theory]
    [InlineData("cadena", PlanSuscripcion.Cadena)]
    [InlineData("BOTICA", PlanSuscripcion.Botica)]
    [InlineData(null, PlanSuscripcion.Farmacia)]
    [InlineData("1", PlanSuscripcion.Farmacia)]
    public async Task Registrar_ShouldStoreThePlanFromTheLink(string? id, PlanSuscripcion esperado) =>
        _ = (await RegistrarAsync(id)).Plan.Should().Be(esperado);

    [Fact]
    public async Task Sucursales_ShouldStopAtTheTrialLimit()
    {
        _ = await RegistrarAsync("botica");

        _ = (await Sender.Send(NuevaSucursal())).IsSuccess.Should().BeTrue();
        _ = (await Sender.Send(NuevaSucursal())).IsSuccess.Should().BeTrue();
        var cuarta = await Sender.Send(NuevaSucursal());

        _ = cuarta.Error.Code.Should().Be("Plan.LimiteSucursales");
    }

    [Fact]
    public async Task CargaMasiva_ShouldImportNothing_WhenTheFileDoesNotFit()
    {
        var empresa = await RegistrarAsync(null);
        var filas = Enumerable.Range(0, 3).Select(_ => new SucursalImportRow("Sede", "Av. Test 123", Licencia())).ToList();

        var result = await Sender.Send(new CargaMasivaSucursalesCommand(filas));

        _ = result.Error.Code.Should().Be("Plan.LimiteSucursales");
        _ = (await DbContext.Sucursales.AsNoTracking().CountAsync(s => s.TenantId == empresa.Id)).Should().Be(1);
    }

    [Fact]
    public async Task Usuarios_ShouldStopAtThePlanLimit_IncludingReactivations()
    {
        var empresa = await RegistrarAsync("botica");
        await ActivarAsync(empresa, PlanSuscripcion.Botica);
        var sucursalId = (await DbContext.Sucursales.AsNoTracking().SingleAsync(s => s.TenantId == empresa.Id)).Id;

        async Task<Guid> EmpleadoAsync()
        {
            var empleado = Empleado.Create(sucursalId, "Ana", "Perez", "Gomez").Value!;
            _ = DbContext.Empleados.Add(empleado);
            _ = await DbContext.SaveChangesAsync();
            return empleado.Id;
        }

        async Task<Domain.Common.Result<Guid>> CuentaAsync()
        {
            return await Sender.Send(new RegisterAccountCommand(await EmpleadoAsync(), $"u{Guid.NewGuid():N}"[..20], RegistroEmpresaBuilder.Password));
        }

        var segunda = await CuentaAsync();
        _ = segunda.IsSuccess.Should().BeTrue();
        _ = (await CuentaAsync()).IsSuccess.Should().BeTrue();
        _ = (await CuentaAsync()).Error.Code.Should().Be("Plan.LimiteUsuarios");

        // A deactivated account frees its slot, and cannot come back once the slot is taken
        _ = (await Sender.Send(new UpdateCuentaCommand(segunda.Value, false, null, false))).IsSuccess.Should().BeTrue();
        _ = (await CuentaAsync()).IsSuccess.Should().BeTrue();
        var reactivar = await Sender.Send(new UpdateCuentaCommand(segunda.Value, true, null, false));

        _ = reactivar.Error.Code.Should().Be("Plan.LimiteUsuarios");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Consulta_ShouldReportWhatTheCompanyUses(bool comoOperador)
    {
        var empresa = await RegistrarAsync("botica");
        var periodo = empresa.PeriodoLecturasEn(DateTimeOffset.UtcNow);
        _ = await DbContext.ReservarLecturaIaAsync(empresa.Id, periodo, 30, CancellationToken.None);
        if (comoOperador)
        {
            _ = await RegistrarAsync(null);
            CurrentUser.EsAdminPlataforma = true;
        }

        var result = await Sender.Send(new GetEmpresaByIdQuery(empresa.Id));
        CurrentUser.EsAdminPlataforma = false;

        _ = result.Value!.Consumo.Should().Be(new ConsumoPlan(1, 1, 1));
        _ = result.Value.CantidadSucursales.Should().Be(1);
    }

    [Fact]
    public async Task LecturasIa_ShouldNeverPassTheLimit_EvenWithConcurrentRequests()
    {
        var empresa = await RegistrarAsync(null);
        var periodo = empresa.PeriodoLecturasEn(DateTimeOffset.UtcNow);

        async Task<bool> ReservarAsync()
        {
            using var scope = Factory.CreateTestScope();
            var context = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            return await context.ReservarLecturaIaAsync(empresa.Id, periodo, 5, CancellationToken.None);
        }

        var reservas = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => ReservarAsync()));

        _ = reservas.Count(r => r).Should().Be(5);
        _ = (await DbContext.LecturasIaPeriodos.AsNoTracking().SingleAsync(l => l.EmpresaId == empresa.Id)).Cantidad.Should().Be(5);

        await DbContext.DevolverLecturaIaAsync(empresa.Id, periodo, CancellationToken.None);
        _ = (await ReservarAsync()).Should().BeTrue();
    }

    [Fact]
    public async Task Sucursales_ShouldNeverPassTheLimit_WithConcurrentCreations()
    {
        var empresa = await RegistrarAsync(null);

        async Task<bool> CrearAsync()
        {
            using var scope = Factory.CreateTestScope();
            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            return (await sender.Send(NuevaSucursal())).IsSuccess;
        }

        var creadas = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => CrearAsync()));

        _ = creadas.Count(c => c).Should().Be(2);
        _ = (await DbContext.Sucursales.AsNoTracking().CountAsync(s => s.TenantId == empresa.Id)).Should().Be(3);
    }
}
