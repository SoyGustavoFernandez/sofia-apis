using FluentAssertions;
using SOFIA.Application.Profesionales.Commands.UpdateProfesionalSalud;

namespace SOFIA.UnitTests.Profesionales.Commands.UpdateProfesionalSalud;

public class UpdateProfesionalSaludCommandValidatorTests
{
    private readonly UpdateProfesionalSaludCommandValidator _validator = new();

    private static UpdateProfesionalSaludCommand Valid() => new(Guid.NewGuid(), "CMP-123", "Dra. Ana Torres", null);

    [Fact]
    public void Validate_ShouldPass_WhenCommandIsValid() => _ = _validator.Validate(Valid()).IsValid.Should().BeTrue();

    [Fact]
    public void Validate_ShouldFail_WhenIdIsEmpty() => _ = _validator.Validate(Valid() with { Id = Guid.Empty }).IsValid.Should().BeFalse();

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_ShouldFail_WhenRequiredTextIsBlank(string value)
    {
        _ = _validator.Validate(Valid() with { NumeroRegistro = value }).IsValid.Should().BeFalse();
        _ = _validator.Validate(Valid() with { NombrePrescriptor = value }).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validate_ShouldFail_WhenAnyTextExceedsItsMaximumLength()
    {
        _ = _validator.Validate(Valid() with { NumeroRegistro = new string('a', 51) }).IsValid.Should().BeFalse();
        _ = _validator.Validate(Valid() with { NombrePrescriptor = new string('a', 151) }).IsValid.Should().BeFalse();
        _ = _validator.Validate(Valid() with { DireccionClinica = new string('a', 256) }).IsValid.Should().BeFalse();
    }
}
