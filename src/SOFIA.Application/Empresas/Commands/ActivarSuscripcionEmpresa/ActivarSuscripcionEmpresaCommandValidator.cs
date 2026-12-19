using FluentValidation;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Empresas.Commands.ActivarSuscripcionEmpresa;

public class ActivarSuscripcionEmpresaCommandValidator : AbstractValidator<ActivarSuscripcionEmpresaCommand>
{
    public ActivarSuscripcionEmpresaCommandValidator()
    {
        _ = RuleFor(x => x.Id).NotEmpty();
        _ = RuleFor(x => x.Plan).IsInEnum();
        _ = RuleFor(x => x.LimiteSucursales).InclusiveBetween(1, Empresa.LimiteMaximo);
        _ = RuleFor(x => x.LimiteUsuarios).InclusiveBetween(1, Empresa.LimiteMaximo);
        _ = RuleFor(x => x.LimiteLecturasIa).InclusiveBetween(0, Empresa.LimiteMaximo);

        _ = RuleFor(x => x.FechaVencimiento)
            .Must(fecha => fecha > DateTimeOffset.UtcNow).WithMessage("The expiry date must be in the future.");
    }
}
