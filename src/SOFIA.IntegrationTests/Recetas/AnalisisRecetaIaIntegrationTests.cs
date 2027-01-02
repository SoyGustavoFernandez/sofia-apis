using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Models;
using SOFIA.Application.Recetas.Commands.ConfigurarAnalisisRecetaIa;
using SOFIA.Application.Recetas.Queries.GetAnalisisRecetaIa;
using SOFIA.Domain.Entities;
using SOFIA.IntegrationTests.Infrastructure;

namespace SOFIA.IntegrationTests.Recetas;

public class AnalisisRecetaIaIntegrationTests(SofiaWebAppFactory factory) : BaseIntegrationTest(factory)
{
    [Fact]
    public async Task Configurar_ShouldPersistTheOptInAndAuditTheNoticeVersion_WhenAnAdminActivates()
    {
        // Arrange
        var sucursal = Sucursal.Create($"Suc{Guid.NewGuid():N}"[..20], "Av. Test 123", $"LIC{Guid.NewGuid():N}"[..10]).Value!;
        _ = DbContext.Sucursales.Add(sucursal);
        _ = await DbContext.SaveChangesAsync();
        var empleado = Empleado.Create(sucursal.Id, "Ana", "Perez", "Gomez").Value!;
        _ = DbContext.Empleados.Add(empleado);
        _ = await DbContext.SaveChangesAsync();
        CurrentUser.Empleado = empleado.Id;
        CurrentUser.Admin = true;
        var empresa = Empresa.Create($"Botica {Guid.NewGuid():N}"[..30]).Value!;
        _ = DbContext.Empresas.Add(empresa);
        _ = await DbContext.SaveChangesAsync();
        CurrentUser.Empresa = empresa.Id;
        _ = (await Sender.Send(new GetAnalisisRecetaIaQuery())).Value!.Activo.Should().BeFalse();

        // Act
        var result = await Sender.Send(new ConfigurarAnalisisRecetaIaCommand(true, true));

        // Assert
        _ = result.IsSuccess.Should().BeTrue();
        _ = (await Sender.Send(new GetAnalisisRecetaIaQuery())).Value!.Should().Be(new AnalisisRecetaIaDto(true, true, true));
        var evento = await DbContext.AuditoriasEventosSeguridad.AsNoTracking().IgnoreQueryFilters()
            .SingleAsync(e => e.RegistroIdAfectado == empresa.Id);
        _ = evento.TipoAccion.Should().Be(AuditEventos.RecetaIaActivar);
        _ = evento.PayloadNuevo.Should().Be(ConfigurarAnalisisRecetaIaCommand.VersionAviso);
    }
}
