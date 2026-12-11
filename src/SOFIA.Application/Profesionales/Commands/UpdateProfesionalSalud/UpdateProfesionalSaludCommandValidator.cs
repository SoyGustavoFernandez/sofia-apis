using FluentValidation;

namespace SOFIA.Application.Profesionales.Commands.UpdateProfesionalSalud;

public class UpdateProfesionalSaludCommandValidator : AbstractValidator<UpdateProfesionalSaludCommand>
{
    public UpdateProfesionalSaludCommandValidator()
    {
        _ = RuleFor(v => v.Id).NotEmpty().WithMessage("Id is required.");

        _ = RuleFor(v => v.NumeroRegistro)
            .NotEmpty().WithMessage("NumeroRegistro is required.")
            .MaximumLength(50).WithMessage("NumeroRegistro must not exceed 50 characters.");

        _ = RuleFor(v => v.NombrePrescriptor)
            .NotEmpty().WithMessage("NombrePrescriptor is required.")
            .MaximumLength(150).WithMessage("NombrePrescriptor must not exceed 150 characters.");

        _ = RuleFor(v => v.DireccionClinica).MaximumLength(255).WithMessage("DireccionClinica must not exceed 255 characters.");
    }
}
