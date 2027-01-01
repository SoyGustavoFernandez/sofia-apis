using FluentValidation;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Sunat.Commands.ReemitirComprobanteSunat;

public class ReemitirComprobanteSunatCommandValidator : AbstractValidator<ReemitirComprobanteSunatCommand>
{
    public const int NombreMaxLength = 200;

    public ReemitirComprobanteSunatCommandValidator()
    {
        _ = RuleFor(x => x.ComprobanteId).NotEmpty();
        _ = RuleFor(x => x.Cliente!.Nombre).MaximumLength(NombreMaxLength).When(x => x.Cliente is not null);
        _ = RuleFor(x => x.Cliente!.Direccion).MaximumLength(SunatComprobanteEmitido.DireccionClienteMaxLength).When(x => x.Cliente is not null);
    }
}
