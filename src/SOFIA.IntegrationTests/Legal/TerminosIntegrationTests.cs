using System.Net;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Legal;
using SOFIA.Application.Legal.Commands.AceptarTerminos;
using SOFIA.Application.Legal.Commands.GuardarDatosTitular;
using SOFIA.Application.Legal.Queries.GetDatosTitular;
using SOFIA.Application.Legal.Queries.GetEstadoTerminos;
using SOFIA.IntegrationTests.Infrastructure;

namespace SOFIA.IntegrationTests.Legal;

public class TerminosIntegrationTests(SofiaWebAppFactory factory) : BaseIntegrationTest(factory)
{
    [Fact]
    public async Task SignUp_ShouldRecordTheAcceptance_AndACompanyWithoutOneIsAskedUntilItsAdminAccepts()
    {
        CurrentUser.Empresa = null;
        var usuario = $"term_{Guid.NewGuid():N}"[..20];
        var registro = await Sender.Send(RegistroEmpresaBuilder.Nuevo(usuario));
        _ = registro.IsSuccess.Should().BeTrue();
        var cuenta = await DbContext.Cuentas.IgnoreQueryFilters().AsNoTracking().SingleAsync(c => c.NombreUsuario == usuario);
        CurrentUser.Empresa = cuenta.TenantId;
        CurrentUser.Admin = true;
        CurrentUser.Cuenta = cuenta.Id;

        var alRegistrar = await Sender.Send(new GetEstadoTerminosQuery());

        // Stands for a company that signed up before the terms existed
        _ = await DbContext.Database.ExecuteSqlAsync($"DELETE FROM Terminos_Aceptaciones WHERE TenantId = {cuenta.TenantId}");
        var antigua = await Sender.Send(new GetEstadoTerminosQuery());
        var aceptada = await Sender.Send(new AceptarTerminosCommand(TerminosVigentes.Version));
        var despues = await Sender.Send(new GetEstadoTerminosQuery());

        _ = alRegistrar.Value!.PendienteDeAceptar.Should().BeFalse();
        _ = antigua.Value!.PendienteDeAceptar.Should().BeTrue();
        _ = aceptada.IsSuccess.Should().BeTrue();
        _ = despues.Value!.PendienteDeAceptar.Should().BeFalse();
    }

    [Fact]
    public async Task DatosTitular_ShouldBePublic_AfterTheOperatorSavesThem()
    {
        CurrentUser.EsAdminPlataforma = true;
        var guardado = await Sender.Send(new GuardarDatosTitularCommand
        {
            RazonSocial = "Titular de Prueba",
            Domicilio = "Av. Prueba 123",
            Correo = "soporte@sofia.test",
            Telefono = "51987654321",
        });
        CurrentUser.EsAdminPlataforma = false;
        CurrentUser.Empresa = null;

        var leido = await Sender.Send(new GetDatosTitularQuery());
        var client = Factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        var anonimo = await client.GetAsync("/api/v1/legal/titular");

        _ = guardado.IsSuccess.Should().BeTrue();
        _ = leido.Value!.RazonSocial.Should().Be("Titular de Prueba");
        _ = anonimo.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
