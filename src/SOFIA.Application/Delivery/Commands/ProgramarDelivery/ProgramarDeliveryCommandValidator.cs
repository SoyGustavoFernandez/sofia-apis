using FluentValidation;

namespace SOFIA.Application.Delivery.Commands.ProgramarDelivery;

public class ProgramarDeliveryCommandValidator : AbstractValidator<ProgramarDeliveryCommand>
{
    public ProgramarDeliveryCommandValidator()
    {
        _ = RuleFor(v => v.VentaId).NotEmpty().WithMessage("VentaId is required.");

        _ = RuleFor(v => v.PlataformaServicio)
            .NotEmpty().WithMessage("PlataformaServicio is required.")
            .MaximumLength(50).WithMessage("PlataformaServicio must not exceed 50 characters.");

        _ = RuleFor(v => v.DireccionEntrega)
            .NotEmpty().WithMessage("DireccionEntrega is required.")
            .MaximumLength(255).WithMessage("DireccionEntrega must not exceed 255 characters.");

        _ = RuleFor(v => v.CodigoRastreo).MaximumLength(100).WithMessage("CodigoRastreo must not exceed 100 characters.");
        _ = RuleFor(v => v.RepartidorNombre).MaximumLength(150).WithMessage("RepartidorNombre must not exceed 150 characters.");
        _ = RuleFor(v => v.EvidenciaFotograficaUrl).MaximumLength(500).WithMessage("EvidenciaFotograficaUrl must not exceed 500 characters.");
    }
}
