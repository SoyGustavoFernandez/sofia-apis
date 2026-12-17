using Microsoft.EntityFrameworkCore;
using SOFIA.API.Services;
using SOFIA.Application.Security;
using SOFIA.Domain.ValueObjects;
using SOFIA.IntegrationTests.Infrastructure;

namespace SOFIA.IntegrationTests.Security;

public class RolesBaseIntegrationTests(SofiaWebAppFactory factory) : BaseIntegrationTest(factory)
{
    [Fact]
    public void Crear_ShouldOnlyUsePermissionsTheApiEnforces()
    {
        var roles = RolesBase.Crear(PermissionCatalog.Pairs);

        foreach (var rol in roles)
        {
            _ = rol.Permisos.Should().OnlyContain(p => PermissionCatalog.Pairs.Contains(p), because: rol.Nombre);
            _ = rol.Permisos.Should().OnlyHaveUniqueItems(because: rol.Nombre);
            _ = rol.Permisos.Should().NotBeEmpty(because: rol.Nombre);
        }
    }

    [Fact]
    public void Crear_ShouldKeepSecurityAndCompanyEditingForAdminOnlyAndAuditReadForTheAuditor()
    {
        var roles = RolesBase.Crear(PermissionCatalog.Pairs);

        foreach (var rol in roles)
        {
            _ = rol.Permisos.Should().NotContain(p => p.Module == "Seguridad", because: rol.Nombre);
            _ = rol.Permisos.Should().NotContain(p => p.Module == "Auditoria" && (rol.Nombre != "Auditor" || p.Action != "Leer"), because: rol.Nombre);
            _ = rol.Permisos.Should().NotContain(("Empresas", "Actualizar"), because: rol.Nombre);
        }
    }

    [Fact]
    public void Crear_ShouldLetTheAuditorReadTheAuditTrail()
    {
        var auditor = RolesBase.Crear(PermissionCatalog.Pairs).Single(r => r.Nombre == "Auditor");

        _ = auditor.Permisos.Should().Contain(("Auditoria", "Leer"));
    }

    [Fact]
    public async Task Registrar_ShouldLeaveTheBaseRolesVisibleToTheNewCompany()
    {
        CurrentUser.Empresa = null;
        var usuario = $"roles_{Guid.NewGuid():N}"[..20];
        var registro = RegistroEmpresaBuilder.Nuevo(usuario);

        var result = await Sender.Send(registro);

        _ = result.IsSuccess.Should().BeTrue();
        var ruc = Ruc.Create(registro.RUC).Value!;
        var empresaId = await DbContext.Empresas.IgnoreQueryFilters().Where(e => e.RUC == ruc).Select(e => e.Id).SingleAsync();
        CurrentUser.Empresa = empresaId;

        var roles = await DbContext.Roles.Select(r => r.NombreRol).ToListAsync();
        _ = roles.Should().BeEquivalentTo("Admin", "Gerente", "Farmaceutico", "Tecnico", "Cajero", "Auditor");

        var permisosCajero = await DbContext.PermisosRol
            .Where(p => p.Rol!.NombreRol == "Cajero")
            .Select(p => new { p.ModuloSistema, p.Accion })
            .ToListAsync();
        _ = permisosCajero.Should().Contain(p => p.ModuloSistema == "Ventas" && p.Accion == "Crear");
        _ = permisosCajero.Should().NotContain(p => p.ModuloSistema == "Ventas" && p.Accion == "Anular");
    }
}
