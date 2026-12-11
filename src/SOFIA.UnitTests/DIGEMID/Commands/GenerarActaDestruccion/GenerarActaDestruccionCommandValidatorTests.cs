using FluentAssertions;
using SOFIA.Application.DIGEMID.Commands.GenerarActaDestruccion;

namespace SOFIA.UnitTests.DIGEMID.Commands.GenerarActaDestruccion;

public class GenerarActaDestruccionCommandValidatorTests
{
    private readonly GenerarActaDestruccionCommandValidator _validator = new();

    private static GenerarActaDestruccionCommand Valid() =>
        new("RES-001", "Residuos SAC", null, new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc), Guid.NewGuid(), null);

    [Fact]
    public void Validate_ShouldPass_WhenCommandIsValid() => _ = _validator.Validate(Valid()).IsValid.Should().BeTrue();

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_ShouldFail_WhenRequiredTextIsBlank(string value)
    {
        _ = _validator.Validate(Valid() with { NumeroResolucionInterna = value }).IsValid.Should().BeFalse();
        _ = _validator.Validate(Valid() with { EmpresaResiduosBiocontaminados = value }).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validate_ShouldFail_WhenRegenteOrDateIsMissing()
    {
        _ = _validator.Validate(Valid() with { RegenteResponsableId = Guid.Empty }).IsValid.Should().BeFalse();
        _ = _validator.Validate(Valid() with { FechaEjecucion = default }).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validate_ShouldFail_WhenAnyTextExceedsItsMaximumLength()
    {
        _ = _validator.Validate(Valid() with { NumeroResolucionInterna = new string('a', 51) }).IsValid.Should().BeFalse();
        _ = _validator.Validate(Valid() with { EmpresaResiduosBiocontaminados = new string('a', 151) }).IsValid.Should().BeFalse();
        _ = _validator.Validate(Valid() with { ManifiestoTransporteDoc = new string('a', 51) }).IsValid.Should().BeFalse();
        _ = _validator.Validate(Valid() with { RutaActaFirmadaPdf = new string('a', 501) }).IsValid.Should().BeFalse();
    }
}
