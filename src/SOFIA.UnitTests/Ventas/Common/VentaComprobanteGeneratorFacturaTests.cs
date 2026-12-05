using FluentAssertions;
using MockQueryable.Moq;
using Moq;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Ventas.Common;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;
using SOFIA.UnitTests.Sunat;

namespace SOFIA.UnitTests.Ventas.Common;

public class VentaComprobanteGeneratorFacturaTests
{
    private readonly Mock<IApplicationDbContext> _dbContextMock = new();
    private readonly List<SunatComprobanteEmitido> _comprobantes = [];
    private readonly Guid _sucursalId = Guid.NewGuid();

    private void SetupMocks(List<SunatSerieFiscal> series, bool facturacionHabilitada = false, List<PacienteCliente>? pacientes = null)
    {
        EmisorMocks.Setup(_dbContextMock, _sucursalId);
        _ = _dbContextMock.Setup(c => c.Pacientes).Returns((pacientes ?? []).BuildMockDbSet().Object);
        _ = _dbContextMock.Setup(c => c.SUNATSeriesFiscales).Returns(series.BuildMockDbSet().Object);
        var comprobantesMock = _comprobantes.BuildMockDbSet();
        _ = comprobantesMock.Setup(d => d.Add(It.IsAny<SunatComprobanteEmitido>())).Callback<SunatComprobanteEmitido>(_comprobantes.Add);
        _ = _dbContextMock.Setup(c => c.SUNATComprobantesEmitidos).Returns(comprobantesMock.Object);
        var configs = facturacionHabilitada
            ? new List<SunatTenantConfig> { SunatTenantConfig.Create(Guid.NewGuid(), "v1.cifrado", null, true, DateTime.UtcNow.AddDays(-1)).Value! }
            : [];
        _ = _dbContextMock.Setup(c => c.SUNATConfiguraciones).Returns(configs.BuildMockDbSet().Object);
    }

    private SunatSerieFiscal Serie(TipoComprobante tipo, string prefijo, int correlativo = 3)
    {
        var serie = SunatSerieFiscal.Create(_sucursalId, tipo, prefijo, 0, SunatSerieFiscal.EstadoActiva).Value!;
        _ = _dbContextMock.Setup(c => c.IncrementarCorrelativoSunatAsync(serie.Id, It.IsAny<CancellationToken>())).ReturnsAsync(correlativo);
        return serie;
    }

    private Venta NuevaVenta(Guid? clienteId = null, params DetalleVenta[] detalles) =>
        Venta.Create(_sucursalId, Guid.NewGuid(), clienteId, Guid.NewGuid(), detalles.Length == 0 ? [DetalleVenta.Create(Guid.NewGuid(), 1, 100, 60).Value!] : [.. detalles]).Value!;

    private static DetalleVenta Linea(decimal cantidad, decimal precio, AfectacionIgv afectacion = AfectacionIgv.Gravado) =>
        DetalleVenta.Create(Guid.NewGuid(), cantidad, precio, 1, afectacionIgv: afectacion).Value!;

    [Fact]
    public async Task EmitirComprobanteAsync_Factura_UsesTheActiveFSeriesAndTheBuyersRuc()
    {
        var ruc = SunatTestData.RucValido();
        var factura = Serie(TipoComprobante.Factura, "F001", 12);
        SetupMocks([Serie(TipoComprobante.Boleta, "B001"), factura]);
        var datos = new DatosComprobanteVenta(TipoComprobante.Factura, new ClienteFacturaDto($" {ruc} ", " Clinica SAC ", " Av. Peru 1 "));

        var result = await VentaComprobanteGenerator.EmitirComprobanteAsync(_dbContextMock.Object, NuevaVenta(), _sucursalId, datos, CancellationToken.None);

        _ = result.IsSuccess.Should().BeTrue();
        _ = result.Value!.Numero.Should().Be("F001-00000012");
        _ = result.Value.Tipo.Should().Be(nameof(TipoComprobante.Factura));
        _ = result.Value.ClienteDireccion.Should().Be("Av. Peru 1");
        var comprobante = _comprobantes.Should().ContainSingle().Subject;
        _ = comprobante.SerieId.Should().Be(factura.Id);
        _ = comprobante.TipoDocIdentidadCliente.Should().Be(TipoDocumentoIdentidad.Ruc);
        _ = comprobante.NumeroIdentidadCliente.Should().Be(ruc);
        _ = comprobante.RazonSocialCliente.Should().Be("Clinica SAC");
        _ = comprobante.DireccionCliente.Should().Be("Av. Peru 1");
    }

    [Fact]
    public async Task EmitirComprobanteAsync_FacturaWithoutCustomer_FailsWithoutConsumingCorrelative()
    {
        SetupMocks([Serie(TipoComprobante.Factura, "F001")]);

        var result = await VentaComprobanteGenerator.EmitirComprobanteAsync(
            _dbContextMock.Object, NuevaVenta(), _sucursalId, new DatosComprobanteVenta(TipoComprobante.Factura), CancellationToken.None);

        _ = result.Error.Code.Should().Be("Venta.ClienteFactura.Requerido");
        _dbContextMock.Verify(c => c.IncrementarCorrelativoSunatAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task EmitirComprobanteAsync_FacturaWithoutFSeries_FailsWithoutConsumingCorrelative()
    {
        SetupMocks([Serie(TipoComprobante.Boleta, "B001")]);
        var datos = new DatosComprobanteVenta(TipoComprobante.Factura, new ClienteFacturaDto(SunatTestData.RucValido(), "Clinica SAC"));

        var result = await VentaComprobanteGenerator.EmitirComprobanteAsync(_dbContextMock.Object, NuevaVenta(), _sucursalId, datos, CancellationToken.None);

        _ = result.Error.Code.Should().Be("Venta.SerieFactura.NoConfigurada");
        _ = _comprobantes.Should().BeEmpty();
    }

    [Theory]
    [InlineData(TipoComprobante.Ticket)]
    [InlineData(TipoComprobante.NotaCredito)]
    [InlineData(TipoComprobante.Proforma)]
    public async Task EmitirComprobanteAsync_TypeThatIsNotASaleDocument_Fails(TipoComprobante tipo)
    {
        SetupMocks([Serie(TipoComprobante.Boleta, "B001")]);

        var result = await VentaComprobanteGenerator.EmitirComprobanteAsync(
            _dbContextMock.Object, NuevaVenta(), _sucursalId, new DatosComprobanteVenta(tipo), CancellationToken.None);

        _ = result.Error.Code.Should().Be("Venta.TipoComprobante.NoPermitido");
    }

    [Fact]
    public async Task EmitirComprobanteAsync_NoType_DefaultsToBoleta()
    {
        SetupMocks([Serie(TipoComprobante.Boleta, "B002")]);

        var result = await VentaComprobanteGenerator.EmitirComprobanteAsync(_dbContextMock.Object, NuevaVenta(), _sucursalId, new DatosComprobanteVenta(), CancellationToken.None);

        _ = result.Value!.Numero.Should().StartWith("B002-");
    }

    [Fact]
    public async Task EmitirComprobanteAsync_AnonymousBoletaAbove700WithBillingEnabled_FailsWithoutConsumingCorrelative()
    {
        SetupMocks([Serie(TipoComprobante.Boleta, "B001")], facturacionHabilitada: true);

        var result = await VentaComprobanteGenerator.EmitirComprobanteAsync(
            _dbContextMock.Object, NuevaVenta(null, Linea(1, 700.01m)), _sucursalId, new DatosComprobanteVenta(), CancellationToken.None);

        _ = result.Error.Code.Should().Be("Venta.Boleta.ClienteRequerido");
        _dbContextMock.Verify(c => c.IncrementarCorrelativoSunatAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task EmitirComprobanteAsync_AnonymousBoletaAbove700WithoutBilling_IssuesAsToday()
    {
        SetupMocks([Serie(TipoComprobante.Boleta, "B001")]);

        var result = await VentaComprobanteGenerator.EmitirComprobanteAsync(
            _dbContextMock.Object, NuevaVenta(null, Linea(1, 900m)), _sucursalId, new DatosComprobanteVenta(), CancellationToken.None);

        _ = result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task EmitirComprobanteAsync_AnonymousBoletaOfExactly700WithBilling_Issues()
    {
        SetupMocks([Serie(TipoComprobante.Boleta, "B001")], facturacionHabilitada: true);

        var result = await VentaComprobanteGenerator.EmitirComprobanteAsync(
            _dbContextMock.Object, NuevaVenta(null, Linea(2, 350m)), _sucursalId, new DatosComprobanteVenta(), CancellationToken.None);

        _ = result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task EmitirComprobanteAsync_IdentifiedBoletaAbove700WithBilling_Issues()
    {
        var paciente = PacienteCliente.Create(TipoDocumentoIdentidad.Dni, "45781236", "Juan Perez", new DateOnly(1990, 1, 1), null).Value!;
        SetupMocks([Serie(TipoComprobante.Boleta, "B001")], facturacionHabilitada: true, pacientes: [paciente]);

        var result = await VentaComprobanteGenerator.EmitirComprobanteAsync(
            _dbContextMock.Object, NuevaVenta(paciente.Id, Linea(1, 1500m)), _sucursalId, new DatosComprobanteVenta(), CancellationToken.None);

        _ = result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task EmitirComprobanteAsync_BoletaAbove700ForRucPatientWithWrongCheckDigit_FailsWithoutConsumingCorrelative()
    {
        var paciente = PacienteCliente.Create(TipoDocumentoIdentidad.Ruc, SunatTestData.RucConDigitoErrado(), "Clinica SAC", new DateOnly(1990, 1, 1), null).Value!;
        SetupMocks([Serie(TipoComprobante.Boleta, "B001")], facturacionHabilitada: true, pacientes: [paciente]);

        var result = await VentaComprobanteGenerator.EmitirComprobanteAsync(
            _dbContextMock.Object, NuevaVenta(paciente.Id, Linea(1, 700.01m)), _sucursalId, new DatosComprobanteVenta(), CancellationToken.None);

        _ = result.Error.Code.Should().Be("Venta.Boleta.ClienteRequerido");
        _dbContextMock.Verify(c => c.IncrementarCorrelativoSunatAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task EmitirComprobanteAsync_BoletaOf700ForRucPatientWithWrongCheckDigit_Issues()
    {
        var paciente = PacienteCliente.Create(TipoDocumentoIdentidad.Ruc, SunatTestData.RucConDigitoErrado(), "Clinica SAC", new DateOnly(1990, 1, 1), null).Value!;
        SetupMocks([Serie(TipoComprobante.Boleta, "B001")], facturacionHabilitada: true, pacientes: [paciente]);

        var result = await VentaComprobanteGenerator.EmitirComprobanteAsync(
            _dbContextMock.Object, NuevaVenta(paciente.Id, Linea(1, 700m)), _sucursalId, new DatosComprobanteVenta(), CancellationToken.None);

        _ = result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task EmitirComprobanteAsync_BoletaAbove700ForRucPatientWithValidCheckDigit_Issues()
    {
        var paciente = PacienteCliente.Create(TipoDocumentoIdentidad.Ruc, SunatTestData.RucValido(), "Clinica SAC", new DateOnly(1990, 1, 1), null).Value!;
        SetupMocks([Serie(TipoComprobante.Boleta, "B001")], facturacionHabilitada: true, pacientes: [paciente]);

        var result = await VentaComprobanteGenerator.EmitirComprobanteAsync(
            _dbContextMock.Object, NuevaVenta(paciente.Id, Linea(1, 1500m)), _sucursalId, new DatosComprobanteVenta(), CancellationToken.None);

        _ = result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task EmitirComprobanteAsync_FacturaAbove700WithBilling_IsNotBlockedByTheBoletaRule()
    {
        SetupMocks([Serie(TipoComprobante.Factura, "F001")], facturacionHabilitada: true);
        var datos = new DatosComprobanteVenta(TipoComprobante.Factura, new ClienteFacturaDto(SunatTestData.RucValido(), "Clinica SAC"));

        var result = await VentaComprobanteGenerator.EmitirComprobanteAsync(_dbContextMock.Object, NuevaVenta(null, Linea(1, 1500m)), _sucursalId, datos, CancellationToken.None);

        _ = result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task EmitirComprobanteAsync_MixedAffectation_StoresTheBreakdownWithIgvOnlyOverTaxedLines()
    {
        SetupMocks([Serie(TipoComprobante.Boleta, "B001")]);
        var venta = NuevaVenta(null, Linea(1, 118m), Linea(2, 10m, AfectacionIgv.Exonerado), Linea(1, 5.5m, AfectacionIgv.Inafecto));

        _ = await VentaComprobanteGenerator.EmitirComprobanteAsync(_dbContextMock.Object, venta, _sucursalId, new DatosComprobanteVenta(), CancellationToken.None);

        var comprobante = _comprobantes.Should().ContainSingle().Subject;
        _ = comprobante.MontoTotalVenta.Should().Be(143.5m);
        _ = comprobante.MontoGravadoIgv.Should().Be(100m);
        _ = comprobante.MontoTotalIgv.Should().Be(18m);
        _ = comprobante.MontoExonerado.Should().Be(20m);
        _ = comprobante.MontoInafecto.Should().Be(5.5m);
    }

    [Fact]
    public void TipoEfectivo_NoType_IsBoleta() => new DatosComprobanteVenta().TipoEfectivo.Should().Be(TipoComprobante.Boleta);
}
