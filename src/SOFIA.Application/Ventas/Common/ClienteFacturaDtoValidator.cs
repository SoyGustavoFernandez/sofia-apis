using FluentValidation;
using SOFIA.Application.Sunat;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Ventas.Common;

public class ClienteFacturaDtoValidator : AbstractValidator<ClienteFacturaDto>
{
    public const int RazonSocialMaxLength = 200;

    public ClienteFacturaDtoValidator()
    {
        _ = RuleFor(c => c.Ruc)
            .Must(SunatRuc.EsValido).WithMessage("The RUC must be 11 digits with a valid check digit.");

        _ = RuleFor(c => c.RazonSocial)
            .Must(r => !string.IsNullOrWhiteSpace(r) && r.Trim().Length <= RazonSocialMaxLength)
            .WithMessage("The business name is required and limited to 200 characters.");

        _ = RuleFor(c => c.Direccion)
            .Must(d => d is null || d.Trim().Length <= SunatComprobanteEmitido.DireccionClienteMaxLength)
            .WithMessage("The address is limited to 200 characters.");
    }
}
