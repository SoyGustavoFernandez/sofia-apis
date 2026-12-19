using FluentValidation;

namespace SOFIA.Application.Legal.Commands.AceptarTerminos;

public class AceptarTerminosCommandValidator : AbstractValidator<AceptarTerminosCommand>
{
    public AceptarTerminosCommandValidator() =>
        // A screen left open on an older text must not record consent for the current one
        _ = RuleFor(x => x.Version)
            .Equal(TerminosVigentes.Version).WithMessage("The terms changed; reload to read the current version.");
}
