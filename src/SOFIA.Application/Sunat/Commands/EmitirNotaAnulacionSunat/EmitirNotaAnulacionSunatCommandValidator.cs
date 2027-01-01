using FluentValidation;

namespace SOFIA.Application.Sunat.Commands.EmitirNotaAnulacionSunat;

public class EmitirNotaAnulacionSunatCommandValidator : AbstractValidator<EmitirNotaAnulacionSunatCommand>
{
    public EmitirNotaAnulacionSunatCommandValidator() => _ = RuleFor(x => x.ComprobanteId).NotEmpty();
}
