using FluentValidation;
using SOFIA.Application.Common.Extensions;

namespace SOFIA.Application.Security.Commands.ChangePassword;

public class ChangePasswordCommandValidator : AbstractValidator<ChangePasswordCommand>
{
    public ChangePasswordCommandValidator()
    {
        _ = RuleFor(x => x.CuentaId)
            .NotEmpty().WithMessage("Account ID is required.");

        _ = RuleFor(x => x.CurrentPassword)
            .NotEmpty().WithMessage("Current password is required.");

        // Same rules as account creation and password reset
        _ = RuleFor(x => x.NewPassword)
            .NotEmpty().WithMessage("New password is required.")
            .MustBeValidPassword()
            .NotEqual(x => x.CurrentPassword, StringComparer.Ordinal).WithMessage("New password must be different from the current password.");
    }
}
