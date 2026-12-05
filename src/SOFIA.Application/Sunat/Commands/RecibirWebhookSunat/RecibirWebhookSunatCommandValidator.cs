using FluentValidation;

namespace SOFIA.Application.Sunat.Commands.RecibirWebhookSunat;

public class RecibirWebhookSunatCommandValidator : AbstractValidator<RecibirWebhookSunatCommand>
{
    public const int CuerpoMaximo = 64 * 1024;

    public RecibirWebhookSunatCommandValidator()
    {
        _ = RuleFor(x => x.EmpresaId).NotEmpty();
        _ = RuleFor(x => x.Cuerpo).NotNull().Must(c => c is { Length: > 0 and <= CuerpoMaximo });
    }
}
