using FluentValidation;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;

namespace SOFIA.Application.Onboarding.Commands.RegistrarProductoSinStock;

public class RegistrarProductoSinStockCommandValidator : AbstractValidator<RegistrarProductoSinStockCommand>
{
    public RegistrarProductoSinStockCommandValidator()
    {
        _ = RuleFor(v => v.CodigoNacional)
            .NotEmpty().WithMessage("National code is required.")
            .MaximumLength(Medicamento.CodigoNacionalMaxLength);

        _ = RuleFor(v => v.NombreComercial)
            .NotEmpty().WithMessage("Commercial name is required.")
            .MaximumLength(Medicamento.NombreComercialMaxLength);

        _ = RuleFor(v => v.LaboratorioNombre)
            .NotEmpty().WithMessage("Laboratory is required.")
            .MaximumLength(150);

        _ = RuleFor(v => v.UnidadBaseId)
            .NotEmpty().WithMessage("Unit of measure is required.");

        _ = RuleFor(v => v.CondicionVenta)
            .Must(c => c is CondicionVenta.VentaLibreOTC or CondicionVenta.RecetaSimple)
            .WithMessage("Controlled products need a registered lot.");

        _ = RuleFor(v => v.PrecioVentaBase)
            .GreaterThan(0).WithMessage("Sale price must be greater than zero.");
    }
}
