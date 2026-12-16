using FluentAssertions;
using SOFIA.Application.DIGEMID.Commands.ResolverCuarentena;

namespace SOFIA.UnitTests.DIGEMID.Commands.ResolverCuarentena;

public class ResolverCuarentenaCommandValidatorTests
{
    private readonly ResolverCuarentenaCommandValidator _validator = new();

    private static ActaDestruccionDatos Acta() => new("ACTA-1", "EcoResiduos SAC", null, DateTime.UtcNow, Guid.NewGuid());

    [Theory]
    [InlineData("Liberado")]
    [InlineData("Devuelto")]
    public void Validate_ShouldPass_WhenNoActIsNeeded(string resolucion) =>
        _ = _validator.Validate(new ResolverCuarentenaCommand([Guid.NewGuid()], resolucion, null)).IsValid.Should().BeTrue();

    [Fact]
    public void Validate_ShouldRequireTheActToDestroy()
    {
        _ = _validator.Validate(new ResolverCuarentenaCommand([Guid.NewGuid()], "Destruido", null)).IsValid.Should().BeFalse();
        _ = _validator.Validate(new ResolverCuarentenaCommand([Guid.NewGuid()], "Destruido", Acta())).IsValid.Should().BeTrue();
        _ = _validator.Validate(new ResolverCuarentenaCommand([Guid.NewGuid()], "Destruido", Acta() with { NumeroResolucionInterna = "" })).IsValid.Should().BeFalse();
    }

    [Theory]
    [InlineData("Retenido")]
    [InlineData("liberado")]
    [InlineData("")]
    public void Validate_ShouldFail_WhenResolutionIsNotAnOutcome(string resolucion) =>
        _ = _validator.Validate(new ResolverCuarentenaCommand([Guid.NewGuid()], resolucion, null)).IsValid.Should().BeFalse();

    [Fact]
    public void Validate_ShouldFail_WhenRecordsAreMissingOrRepeated()
    {
        var id = Guid.NewGuid();

        _ = _validator.Validate(new ResolverCuarentenaCommand([], "Liberado", null)).IsValid.Should().BeFalse();
        _ = _validator.Validate(new ResolverCuarentenaCommand([id, id], "Liberado", null)).IsValid.Should().BeFalse();
    }
}
