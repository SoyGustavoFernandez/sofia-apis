using FluentValidation;
using SOFIA.Application.Common.Interfaces;

namespace SOFIA.Application.Security.Commands.Roles.AssignPermission;

public class AssignPermissionToRolCommandValidator : AbstractValidator<AssignPermissionToRolCommand>
{
    public AssignPermissionToRolCommandValidator(IPermissionCatalog catalog)
    {
        _ = RuleFor(v => v.RolId).NotEmpty();
        _ = RuleFor(v => v)
            .Must(v => catalog.Exists(v.ModuloSistema, v.Accion))
            .WithName("Accion")
            .WithErrorCode("PermisoRol.Permiso.NoExiste")
            .WithMessage("El permiso indicado no existe en el sistema.");
    }
}
