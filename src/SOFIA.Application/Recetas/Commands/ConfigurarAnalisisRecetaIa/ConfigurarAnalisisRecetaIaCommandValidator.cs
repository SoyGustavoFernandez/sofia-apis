using FluentValidation;

namespace SOFIA.Application.Recetas.Commands.ConfigurarAnalisisRecetaIa;

public class ConfigurarAnalisisRecetaIaCommandValidator : AbstractValidator<ConfigurarAnalisisRecetaIaCommand>
{
    public ConfigurarAnalisisRecetaIaCommandValidator() =>
        _ = RuleFor(x => x.AceptaEnvioAGoogle)
            .Equal(true)
            .When(x => x.Activar)
            .WithMessage("The notice about sending the image to Google must be accepted.");
}
