using FluentValidation;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Security.Commands.ForgotPassword;

public class ForgotPasswordCommandValidator : AbstractValidator<ForgotPasswordCommand>
{
    public ForgotPasswordCommandValidator() => _ = RuleFor(x => x.Email)
            .NotEmpty().WithMessage("Email is required.")
            .EmailAddress().WithMessage("Email is not valid.")
            .MaximumLength(Empleado.EmailMaxLength).WithMessage($"Email must not exceed {Empleado.EmailMaxLength} characters.");
}
