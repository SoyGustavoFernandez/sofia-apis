using FluentValidation.TestHelper;
using SOFIA.Application.Ventas.Commands.CompletarVenta;
using SOFIA.Application.Ventas.Commands.CreateVenta;
using SOFIA.Application.Ventas.Common;
using SOFIA.Domain.Enums;
using SOFIA.UnitTests.Sunat;

namespace SOFIA.UnitTests.Ventas.Commands;

// The document type and the invoice customer follow the same rules on both charge commands
public class TipoComprobanteVentaValidatorTests
{
    private readonly CreateVentaCommandValidator _create = new();
    private readonly CompletarVentaCommandValidator _completar = new();

    private static CreateVentaCommand Crear(TipoComprobante? tipo, ClienteFacturaDto? cliente) =>
        new(null, Guid.NewGuid(), [new CreateVentaDetailDto(Guid.NewGuid(), 1)], [new CreateVentaPagoDto(MetodoPago.Efectivo, 10, null)], TipoComprobante: tipo, ClienteFactura: cliente);

    private static CompletarVentaCommand Completar(TipoComprobante? tipo, ClienteFacturaDto? cliente) =>
        new(Guid.NewGuid(), [new CreateVentaPagoDto(MetodoPago.Efectivo, 10, null)], TipoComprobante: tipo, ClienteFactura: cliente);

    private static ClienteFacturaDto Cliente(string? ruc = null, string razonSocial = "Clinica SAC", string? direccion = null) =>
        new(ruc ?? SunatTestData.RucValido(), razonSocial, direccion);

    [Fact]
    public void Validate_NoTypeNorCustomer_KeepsTodaysRequestsValid()
    {
        _create.TestValidate(Crear(null, null)).ShouldNotHaveAnyValidationErrors();
        _completar.TestValidate(Completar(null, null)).ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void Validate_FacturaWithValidCustomer_HasNoErrors()
    {
        _create.TestValidate(Crear(TipoComprobante.Factura, Cliente(direccion: "Av. Peru 1"))).ShouldNotHaveAnyValidationErrors();
        _completar.TestValidate(Completar(TipoComprobante.Factura, Cliente())).ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void Validate_FacturaWithoutCustomer_FailsWithStableCode()
    {
        _ = _create.TestValidate(Crear(TipoComprobante.Factura, null)).ShouldHaveValidationErrorFor("ClienteFactura.Requerido");
        _ = _completar.TestValidate(Completar(TipoComprobante.Factura, null)).ShouldHaveValidationErrorFor("ClienteFactura.Requerido");
    }

    [Fact]
    public void Validate_BoletaWithInvoiceCustomer_FailsWithStableCode()
    {
        _ = _create.TestValidate(Crear(TipoComprobante.Boleta, Cliente())).ShouldHaveValidationErrorFor("ClienteFactura.SoloFactura");
        _ = _completar.TestValidate(Completar(null, Cliente())).ShouldHaveValidationErrorFor("ClienteFactura.SoloFactura");
    }

    [Theory]
    [InlineData(TipoComprobante.Ticket)]
    [InlineData(TipoComprobante.NotaCredito)]
    [InlineData(TipoComprobante.NotaDebito)]
    [InlineData(TipoComprobante.Proforma)]
    public void Validate_TypeOtherThanBoletaOrFactura_Fails(TipoComprobante tipo)
    {
        _ = _create.TestValidate(Crear(tipo, null)).ShouldHaveValidationErrorFor(x => x.TipoComprobante);
        _ = _completar.TestValidate(Completar(tipo, null)).ShouldHaveValidationErrorFor(x => x.TipoComprobante);
    }

    [Fact]
    public void Validate_RucWithWrongCheckDigit_Fails()
    {
        _ = _create.TestValidate(Crear(TipoComprobante.Factura, Cliente(SunatTestData.RucConDigitoErrado()))).ShouldHaveValidationErrorFor("ClienteFactura.Ruc");
        _ = _completar.TestValidate(Completar(TipoComprobante.Factura, Cliente(SunatTestData.RucConDigitoErrado()))).ShouldHaveValidationErrorFor("ClienteFactura.Ruc");
    }

    [Fact]
    public void Validate_BlankBusinessName_Fails() =>
        _create.TestValidate(Crear(TipoComprobante.Factura, Cliente(razonSocial: "   "))).ShouldHaveValidationErrorFor("ClienteFactura.RazonSocial");

    [Fact]
    public void Validate_AddressLongerThan200_Fails() =>
        _completar.TestValidate(Completar(TipoComprobante.Factura, Cliente(direccion: new string('x', 201)))).ShouldHaveValidationErrorFor("ClienteFactura.Direccion");
}
