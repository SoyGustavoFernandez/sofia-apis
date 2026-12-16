using FluentAssertions;
using SOFIA.Application.Common.Excel;
using SOFIA.Application.Seguros.Commands.CargaMasivaSeguros;

namespace SOFIA.UnitTests.Seguros.Commands;

public class CargaMasivaSegurosCommandValidatorTests
{
    private readonly CargaMasivaSegurosCommandValidator _validator = new();

    [Fact]
    public void Validate_ValidRows_ShouldPass() =>
        _ = _validator.Validate(new CargaMasivaSegurosCommand([new SeguroImportRow("Aseguradora", "AS-1")])).IsValid.Should().BeTrue();

    [Theory]
    [InlineData("", "AS-1")]
    [InlineData("Aseguradora", "")]
    [InlineData("Aseguradora", "123456789012345678901234567890123456789012345678901")]
    public void Validate_InvalidRow_ShouldFail(string nombre, string codigo) =>
        _ = _validator.Validate(new CargaMasivaSegurosCommand([new SeguroImportRow(nombre, codigo)])).IsValid.Should().BeFalse();

    [Fact]
    public void Validate_TooManyRows_ShouldFail()
    {
        var rows = Enumerable.Range(0, ImportLimits.MaxRows + 1).Select(i => new SeguroImportRow("Aseguradora", $"AS-{i}")).ToList();

        _ = _validator.Validate(new CargaMasivaSegurosCommand(rows)).IsValid.Should().BeFalse();
    }
}
