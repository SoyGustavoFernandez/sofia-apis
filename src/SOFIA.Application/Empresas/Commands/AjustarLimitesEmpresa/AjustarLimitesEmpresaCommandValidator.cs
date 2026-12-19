using FluentValidation;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Empresas.Commands.AjustarLimitesEmpresa;

public class AjustarLimitesEmpresaCommandValidator : AbstractValidator<AjustarLimitesEmpresaCommand>
{
    public AjustarLimitesEmpresaCommandValidator()
    {
        _ = RuleFor(x => x.Id).NotEmpty();
        _ = RuleFor(x => x.LimiteSucursales).InclusiveBetween(1, Empresa.LimiteMaximo);
        _ = RuleFor(x => x.LimiteUsuarios).InclusiveBetween(1, Empresa.LimiteMaximo);
        _ = RuleFor(x => x.LimiteLecturasIa).InclusiveBetween(0, Empresa.LimiteMaximo);
    }
}
