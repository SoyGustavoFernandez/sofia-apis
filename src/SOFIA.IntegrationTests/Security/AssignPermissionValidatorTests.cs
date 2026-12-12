using SOFIA.API.Services;
using SOFIA.Application.Security.Commands.Roles.AssignPermission;

namespace SOFIA.IntegrationTests.Security;

public class AssignPermissionValidatorTests
{
    [Theory]
    [InlineData("Seguridad", "Leer", true)]
    [InlineData("Seguridad", "Volar", false)]
    [InlineData("Inventado", "Leer", false)]
    [InlineData("seguridad", "Leer", false)]
    public void Validate_PermissionPair_AcceptsOnlyCatalogEntries(string modulo, string accion, bool valido)
    {
        var validator = new AssignPermissionToRolCommandValidator(new PermissionCatalog());

        var result = validator.Validate(new AssignPermissionToRolCommand(Guid.NewGuid(), modulo, accion));

        _ = result.IsValid.Should().Be(valido);
    }
}
