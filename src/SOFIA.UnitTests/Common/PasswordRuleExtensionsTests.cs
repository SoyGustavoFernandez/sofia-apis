using FluentValidation;
using FluentValidation.TestHelper;
using SOFIA.Application.Common.Extensions;

namespace SOFIA.UnitTests.Common;

public class PasswordRuleExtensionsTests
{
    private sealed record Input(string Password);

    private sealed class InputValidator : AbstractValidator<Input>
    {
        public InputValidator() => _ = RuleFor(x => x.Password).MustBeValidPassword();
    }

    private readonly InputValidator _validator = new();

    [Theory]
    [InlineData("Segura123")]
    [InlineData("Aa1bcdef")]
    [InlineData("Clave-Nueva_2026!")]
    public void Validate_ShouldPass_WhenPasswordHasLengthCaseMixAndDigit(string password) => _validator.TestValidate(new Input(password)).ShouldNotHaveAnyValidationErrors();

    [Theory]
    [InlineData("Aa1bcde")]
    [InlineData("sinmayuscula1")]
    [InlineData("SINMINUSCULA1")]
    [InlineData("SinDigitoAlguno")]
    public void Validate_ShouldFail_WhenPasswordIsShortOrMissesACharacterClass(string password) => _ = _validator.TestValidate(new Input(password)).ShouldHaveValidationErrorFor(x => x.Password);

    [Fact]
    public void Validate_ShouldAcceptTheMaximumLengthAndRejectOneMore()
    {
        var atLimit = "Aa1" + new string('x', PasswordRuleExtensions.MaxLength - 3);
        _validator.TestValidate(new Input(atLimit)).ShouldNotHaveAnyValidationErrors();
        _ = _validator.TestValidate(new Input(atLimit + "x")).ShouldHaveValidationErrorFor(x => x.Password);
    }
}
