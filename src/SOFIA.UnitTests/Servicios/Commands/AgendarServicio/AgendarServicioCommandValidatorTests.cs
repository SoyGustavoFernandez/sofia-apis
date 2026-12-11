using FluentAssertions;
using SOFIA.Application.Servicios.Commands.AgendarServicio;

namespace SOFIA.UnitTests.Servicios.Commands.AgendarServicio;

public class AgendarServicioCommandValidatorTests
{
    private readonly AgendarServicioCommandValidator _validator = new();

    private static AgendarServicioCommand Valid() =>
        new(Guid.NewGuid(), Guid.NewGuid(), null, new DateTime(2026, 12, 20, 15, 0, 0, DateTimeKind.Utc));

    [Fact]
    public void Validate_ShouldPass_WhenCommandIsValid() => _ = _validator.Validate(Valid()).IsValid.Should().BeTrue();

    [Fact]
    public void Validate_ShouldFail_WhenAnyRequiredValueIsMissing()
    {
        _ = _validator.Validate(Valid() with { ClienteId = Guid.Empty }).IsValid.Should().BeFalse();
        _ = _validator.Validate(Valid() with { ProductoId = Guid.Empty }).IsValid.Should().BeFalse();
        _ = _validator.Validate(Valid() with { FechaHoraProgramada = default }).IsValid.Should().BeFalse();
        _ = _validator.Validate(Valid() with { EstadoCita = "" }).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validate_ShouldFail_WhenEstadoCitaExceedsMaximumLength() => _ = _validator.Validate(Valid() with { EstadoCita = new string('a', 21) }).IsValid.Should().BeFalse();
}
