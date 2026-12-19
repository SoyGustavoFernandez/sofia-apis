using FluentValidation;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Legal.Commands.GuardarDatosTitular;

public class GuardarDatosTitularCommandValidator : AbstractValidator<GuardarDatosTitularCommand>
{
    public GuardarDatosTitularCommandValidator()
    {
        _ = RuleFor(x => x.RazonSocial).NotEmpty().MaximumLength(PlataformaDatosTitular.MaxRazonSocialLength);

        _ = RuleFor(x => x.Ruc)
            .Matches("^[0-9]{11}$").WithMessage("RUC must be exactly 11 digits.")
            .When(x => !string.IsNullOrWhiteSpace(x.Ruc));

        _ = RuleFor(x => x.Domicilio).NotEmpty().MaximumLength(PlataformaDatosTitular.MaxDomicilioLength);

        _ = RuleFor(x => x.Correo).NotEmpty().MaximumLength(PlataformaDatosTitular.MaxCorreoLength).EmailAddress();

        _ = RuleFor(x => x.Telefono)
            .NotEmpty()
            .Matches("^[0-9]{8,15}$").WithMessage("Phone must be 8 to 15 digits including the country code.");
    }
}
