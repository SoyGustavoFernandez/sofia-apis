using FluentValidation;

namespace SOFIA.Application.Common.Extensions;

public static class PasswordRuleExtensions
{
    public const int MinLength = 8;
    public const int MaxLength = 128;

    // Single place for the password policy so account creation, company registration, change and reset cannot drift apart
    public static IRuleBuilderOptions<T, string> MustBeValidPassword<T>(this IRuleBuilder<T, string> rule) => rule
        .MinimumLength(MinLength).WithMessage($"Password must be at least {MinLength} characters long.")
        .MaximumLength(MaxLength).WithMessage($"Password must not exceed {MaxLength} characters.")
        .Matches("[a-z]").WithMessage("Password must contain at least one lowercase letter.")
        .Matches("[A-Z]").WithMessage("Password must contain at least one uppercase letter.")
        .Matches("[0-9]").WithMessage("Password must contain at least one digit.");
}
