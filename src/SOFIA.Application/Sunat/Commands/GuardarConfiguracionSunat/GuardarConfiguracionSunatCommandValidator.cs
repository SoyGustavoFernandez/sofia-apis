using FluentValidation;

namespace SOFIA.Application.Sunat.Commands.GuardarConfiguracionSunat;

public class GuardarConfiguracionSunatCommandValidator : AbstractValidator<GuardarConfiguracionSunatCommand>
{
    public const int SecretoMaxLength = 500;

    public GuardarConfiguracionSunatCommandValidator()
    {
        _ = RuleFor(x => x.EmpresaId).NotEmpty();
        _ = RuleFor(x => x.DesdeUtc).NotEmpty();

        // Checked after trimming: a pasted newline would make every call fail with a transient 401
        _ = RuleFor(x => x.ApiKey).Must(EsSecretoValido!).When(x => x.ApiKey is not null).OverridePropertyName("ApiKey.Invalida");
        _ = RuleFor(x => x.WebhookSecret).Must(EsSecretoValido!).When(x => x.WebhookSecret is not null).OverridePropertyName("WebhookSecret.Invalido");
    }

    // Printable ASCII without spaces, the shape of every key the billing API issues
    public static bool EsSecretoValido(string valor)
    {
        var limpio = valor.Trim();
        return limpio.Length is > 0 and <= SecretoMaxLength && limpio.All(c => c is >= '!' and <= '~');
    }
}
