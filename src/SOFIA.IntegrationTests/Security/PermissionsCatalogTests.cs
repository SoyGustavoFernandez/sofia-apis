using Microsoft.AspNetCore.Mvc;
using SOFIA.API.Controllers;

namespace SOFIA.IntegrationTests.Security;

public class PermissionsCatalogTests
{
    [Fact]
    public void GetPermissionsCatalog_ShouldIncludePermissionsGrantedThroughThePlatformAttribute()
    {
        var controller = new RolesController(null!, null!);

        var ok = controller.GetPermissionsCatalog().Should().BeOfType<OkObjectResult>().Subject;

        var empresas = ((System.Collections.IEnumerable)ok.Value!).Cast<object>()
            .Single(e => (string)e.GetType().GetProperty("Modulo")!.GetValue(e)! == "Empresas");
        var acciones = (IEnumerable<string>)empresas.GetType().GetProperty("Acciones")!.GetValue(empresas)!;
        _ = acciones.Should().Contain(["Leer", "Actualizar"]);
    }
}
