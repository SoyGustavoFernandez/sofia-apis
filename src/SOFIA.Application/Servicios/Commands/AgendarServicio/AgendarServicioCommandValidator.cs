using FluentValidation;

namespace SOFIA.Application.Servicios.Commands.AgendarServicio;

public class AgendarServicioCommandValidator : AbstractValidator<AgendarServicioCommand>
{
    public AgendarServicioCommandValidator()
    {
        _ = RuleFor(v => v.ClienteId).NotEmpty().WithMessage("ClienteId is required.");
        _ = RuleFor(v => v.ProductoId).NotEmpty().WithMessage("ProductoId is required.");
        _ = RuleFor(v => v.FechaHoraProgramada).NotEmpty().WithMessage("FechaHoraProgramada is required.");

        _ = RuleFor(v => v.EstadoCita)
            .NotEmpty().WithMessage("EstadoCita is required.")
            .MaximumLength(20).WithMessage("EstadoCita must not exceed 20 characters.");
    }
}
