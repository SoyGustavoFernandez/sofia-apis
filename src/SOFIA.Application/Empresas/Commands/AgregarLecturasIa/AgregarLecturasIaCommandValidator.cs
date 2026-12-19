using FluentValidation;

namespace SOFIA.Application.Empresas.Commands.AgregarLecturasIa;

public class AgregarLecturasIaCommandValidator : AbstractValidator<AgregarLecturasIaCommand>
{
    public const int MaxPaquetes = 100;

    public AgregarLecturasIaCommandValidator()
    {
        _ = RuleFor(x => x.Id).NotEmpty();
        _ = RuleFor(x => x.Paquetes).InclusiveBetween(1, MaxPaquetes);
    }
}
