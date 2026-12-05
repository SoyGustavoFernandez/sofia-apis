using FluentValidation;

namespace SOFIA.Application.Sunat.Commands.ReintentarEnvioSunat;

public class ReintentarEnvioSunatCommandValidator : AbstractValidator<ReintentarEnvioSunatCommand>
{
    public ReintentarEnvioSunatCommandValidator() => _ = RuleFor(x => x.ComprobanteId).NotEmpty();
}
