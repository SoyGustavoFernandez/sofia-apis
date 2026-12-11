using FluentAssertions;
using SOFIA.Application.Delivery.Commands.ProgramarDelivery;

namespace SOFIA.UnitTests.Delivery.Commands.ProgramarDelivery;

public class ProgramarDeliveryCommandValidatorTests
{
    private readonly ProgramarDeliveryCommandValidator _validator = new();

    private static ProgramarDeliveryCommand Valid() => new(Guid.NewGuid(), "Rappi", null, "Av. Lima 123", null, null);

    [Fact]
    public void Validate_ShouldPass_WhenCommandIsValid() => _ = _validator.Validate(Valid()).IsValid.Should().BeTrue();

    [Fact]
    public void Validate_ShouldFail_WhenVentaIdIsEmpty() => _ = _validator.Validate(Valid() with { VentaId = Guid.Empty }).IsValid.Should().BeFalse();

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_ShouldFail_WhenRequiredTextIsBlank(string value)
    {
        _ = _validator.Validate(Valid() with { PlataformaServicio = value }).IsValid.Should().BeFalse();
        _ = _validator.Validate(Valid() with { DireccionEntrega = value }).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validate_ShouldFail_WhenAnyTextExceedsItsMaximumLength()
    {
        _ = _validator.Validate(Valid() with { PlataformaServicio = new string('a', 51) }).IsValid.Should().BeFalse();
        _ = _validator.Validate(Valid() with { DireccionEntrega = new string('a', 256) }).IsValid.Should().BeFalse();
        _ = _validator.Validate(Valid() with { CodigoRastreo = new string('a', 101) }).IsValid.Should().BeFalse();
        _ = _validator.Validate(Valid() with { RepartidorNombre = new string('a', 151) }).IsValid.Should().BeFalse();
        _ = _validator.Validate(Valid() with { EvidenciaFotograficaUrl = new string('a', 501) }).IsValid.Should().BeFalse();
    }
}
