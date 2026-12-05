using FluentAssertions;
using SOFIA.Application.Devoluciones.Commands.ProcesarDevolucion;
using SOFIA.Domain.Enums;

namespace SOFIA.UnitTests.Devoluciones.Commands.ProcesarDevolucion;

public class ProcesarDevolucionCommandValidatorTests
{
    private readonly ProcesarDevolucionCommandValidator _validator;

    public ProcesarDevolucionCommandValidatorTests() => _validator = new ProcesarDevolucionCommandValidator();

    [Fact]
    public void Validator_WhenValidCommand_ShouldNotHaveAnyErrors()
    {
        // Arrange
        var command = new ProcesarDevolucionCommand(
            Guid.NewGuid(),
            "07",
            "Devolución por producto en mal estado",
            [
                new DevolucionDetalleDto(Guid.NewGuid(), 2m, DestinoDevolucion.Cuarentena_DIGEMID)
            ]
        );

        // Act
        var result = _validator.Validate(command);

        // Assert
        _ = result.IsValid.Should().BeTrue();
    }

    [Fact]
    public void Validator_WhenComprobanteOrigenIdIsEmpty_ShouldHaveErrors()
    {
        // Arrange
        var command = new ProcesarDevolucionCommand(
            Guid.Empty,
            "07",
            "Motivo",
            [new DevolucionDetalleDto(Guid.NewGuid(), 1m, DestinoDevolucion.Reingreso_Venta)]
        );

        // Act
        var result = _validator.Validate(command);

        // Assert
        _ = result.IsValid.Should().BeFalse();
        _ = result.Errors.Should().Contain(e => e.PropertyName == nameof(command.ComprobanteOrigenId));
    }

    [Fact]
    public void Validator_WhenMotivoSunatOrSustentoAreInvalid_ShouldHaveErrors()
    {
        // Arrange
        var command = new ProcesarDevolucionCommand(
            Guid.NewGuid(),
            "", // Empty Motivo
            new string('a', 256), // Exceeds max length
            [new DevolucionDetalleDto(Guid.NewGuid(), 1m, DestinoDevolucion.Reingreso_Venta)]
        );

        // Act
        var result = _validator.Validate(command);

        // Assert
        _ = result.IsValid.Should().BeFalse();
        _ = result.Errors.Should().Contain(e => e.PropertyName == nameof(command.MotivoSunatCatalogo));
        _ = result.Errors.Should().Contain(e => e.PropertyName == nameof(command.SustentoDescriptivo));
    }

    [Fact]
    public void Validator_WhenDetallesAreInvalid_ShouldHaveErrors()
    {
        // Arrange
        var command = new ProcesarDevolucionCommand(
            Guid.NewGuid(),
            "07",
            "Motivo",
            [
                new DevolucionDetalleDto(Guid.Empty, 0m, DestinoDevolucion.Reingreso_Venta)
            ]
        );

        // Act
        var result = _validator.Validate(command);

        // Assert
        _ = result.IsValid.Should().BeFalse();
        _ = result.Errors.Should().Contain(e => e.PropertyName == "Detalles[0].DetalleVentaId");
        _ = result.Errors.Should().Contain(e => e.PropertyName == "Detalles[0].CantidadDevuelta");
    }

    [Fact]
    public void Validator_WhenDetallesListIsEmpty_ShouldHaveErrors()
    {
        // Arrange
        var command = new ProcesarDevolucionCommand(
            Guid.NewGuid(),
            "07",
            "Motivo",
            []
        );

        // Act
        var result = _validator.Validate(command);

        // Assert
        _ = result.IsValid.Should().BeFalse();
        _ = result.Errors.Should().Contain(e => e.PropertyName == nameof(command.Detalles));
    }

    [Fact]
    public void Validator_WhenDestinoIsNotADefinedValue_ShouldHaveErrors()
    {
        var command = new ProcesarDevolucionCommand(Guid.NewGuid(), "07", "Motivo", [new DevolucionDetalleDto(Guid.NewGuid(), 1m, (DestinoDevolucion)99)]);

        var result = _validator.Validate(command);

        _ = result.IsValid.Should().BeFalse();
        _ = result.Errors.Should().Contain(e => e.PropertyName == "Detalles[0].DestinoFisicoLogico");
    }

    [Fact]
    public void Validator_WhenMetodoReembolsoIsNotADefinedValue_ShouldHaveErrors()
    {
        var command = new ProcesarDevolucionCommand(Guid.NewGuid(), "07", "Motivo", [new DevolucionDetalleDto(Guid.NewGuid(), 1m, DestinoDevolucion.Reingreso_Venta)], (MetodoPago)99);

        var result = _validator.Validate(command);

        _ = result.IsValid.Should().BeFalse();
        _ = result.Errors.Should().Contain(e => e.PropertyName == nameof(command.MetodoReembolso));
    }

    [Fact]
    public void Validator_WhenMetodoReembolsoIsOmitted_ShouldDefaultToEfectivo()
    {
        var command = new ProcesarDevolucionCommand(Guid.NewGuid(), "07", "Motivo", [new DevolucionDetalleDto(Guid.NewGuid(), 1m, DestinoDevolucion.Reingreso_Venta)]);

        _ = command.MetodoReembolso.Should().Be(MetodoPago.Efectivo);
        _ = _validator.Validate(command).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("01")]
    [InlineData("06")]
    [InlineData("07")]
    [InlineData("10")]
    public void Validator_WhenReasonIsACatalogCodeWithLines_ShouldPass(string motivo)
    {
        var command = new ProcesarDevolucionCommand(Guid.NewGuid(), motivo, "Motivo", [new DevolucionDetalleDto(Guid.NewGuid(), 1m, DestinoDevolucion.Reingreso_Venta)]);

        _ = _validator.Validate(command).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("04")]
    [InlineData("11")]
    [InlineData("13")]
    [InlineData("99")]
    public void Validator_WhenReasonIsOutsideTheBillingCatalog_ShouldHaveErrors(string motivo)
    {
        var command = new ProcesarDevolucionCommand(Guid.NewGuid(), motivo, "Motivo", [new DevolucionDetalleDto(Guid.NewGuid(), 1m, DestinoDevolucion.Reingreso_Venta)]);

        var result = _validator.Validate(command);

        _ = result.Errors.Should().Contain(e => e.PropertyName == nameof(command.MotivoSunatCatalogo));
    }
}
