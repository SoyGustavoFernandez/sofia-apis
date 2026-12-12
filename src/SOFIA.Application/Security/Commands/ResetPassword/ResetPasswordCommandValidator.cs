using FluentValidation;
using SOFIA.Application.Common.Extensions;

namespace SOFIA.Application.Security.Commands.ResetPassword;

public class ResetPasswordCommandValidator : AbstractValidator<ResetPasswordCommand>
{
    public ResetPasswordCommandValidator()
    {
        _ = RuleFor(x => x.NombreUsuario)
            .NotEmpty().WithMessage("Username is required.");

        _ = RuleFor(x => x.Token)
            .NotEmpty().WithMessage("Recovery token is required.");

        _ = RuleFor(x => x.NewPassword)
            .NotEmpty().WithMessage("New password is required.")
            .MustBeValidPassword();
    }
}
