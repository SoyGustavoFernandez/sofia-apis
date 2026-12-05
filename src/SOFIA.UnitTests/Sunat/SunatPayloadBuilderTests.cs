using System.Text.Json;
using FluentAssertions;
using SOFIA.Application.Sunat.Contracts;
using SOFIA.Application.Sunat.Envios;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;

namespace SOFIA.UnitTests.Sunat;

public class SunatPayloadBuilderTests
{
    private readonly SunatEscenario _e = new();

    private async Task<SunatEnvioBorrador> Construir(SunatComprobanteEmitido comprobante, DateTime? desde = null) =>
        await new SunatPayloadBuilder(_e.Build()).ConstruirAsync(comprobante, _e.EmpresaId, desde ?? DateTime.UtcNow.AddDays(-30), CancellationToken.None);

    private static JsonElement Json(SunatEnvioBorrador borrador) => JsonDocument.Parse(borrador.PayloadJson!).RootElement;

    [Fact]
    public async Task ConstruirAsync_AnonymousBoletaWithMixedAffectation_MapsEveryLineAndOmitsTheCustomer()
    {
        var venta = _e.Venta([_e.Linea(2, 11.8m), _e.Linea(1, 10m, AfectacionIgv.Exonerado), _e.Linea(3, 2.5m, AfectacionIgv.Inafecto)]);
        var comprobante = _e.Comprobante(venta, _e.SerieBoleta, 41.1m, fecha: new DateTime(2026, 12, 4, 2, 30, 15, DateTimeKind.Utc));

        var borrador = await Construir(comprobante);

        _ = borrador.EsValido.Should().BeTrue();
        _ = borrador.ExternalId.Should().Be(venta.Id.ToString());
        _ = borrador.DocumentType.Should().Be("03");
        _ = borrador.Series.Should().Be("B001");
        _ = borrador.Number.Should().Be(7);
        _ = borrador.Ruta.Should().Be(SunatRutas.Invoices);
        var json = Json(borrador);
        _ = json.GetProperty("externalId").GetString().Should().Be(venta.Id.ToString());
        _ = json.GetProperty("issueDate").GetString().Should().Be("2026-12-03");
        _ = json.GetProperty("issueTime").GetString().Should().Be("21:30:15");
        _ = json.GetProperty("currency").GetString().Should().Be("PEN");
        _ = json.GetProperty("pricesIncludeIgv").GetBoolean().Should().BeTrue();
        _ = json.GetProperty("paymentTerms").GetProperty("type").GetString().Should().Be("cash");
        _ = json.TryGetProperty("customer", out _).Should().BeFalse();
        var tipos = json.GetProperty("lines").EnumerateArray().Select(l => l.GetProperty("taxType").GetString()).ToList();
        _ = tipos.Should().BeEquivalentTo([SunatTaxTypes.Taxed, SunatTaxTypes.Exempt, SunatTaxTypes.Unaffected]);
    }

    [Fact]
    public async Task ConstruirAsync_SameComprobanteTwice_ReturnsTheSameExternalIdAndByteIdenticalPayload()
    {
        var venta = _e.Venta([_e.Linea(2, 11.8m), _e.Linea(1, 10m, AfectacionIgv.Exonerado)]);
        var comprobante = _e.Comprobante(venta, _e.SerieBoleta, 33.6m);

        var primero = await Construir(comprobante);
        var segundo = await Construir(comprobante);

        _ = primero.EsValido.Should().BeTrue();
        _ = segundo.ExternalId.Should().Be(primero.ExternalId).And.Be(venta.Id.ToString());
        _ = segundo.Ruta.Should().Be(primero.Ruta);
        _ = segundo.PayloadJson.Should().Be(primero.PayloadJson);
    }

    [Fact]
    public async Task ConstruirAsync_CreditNoteTwice_KeepsTheReturnIdAsExternalId()
    {
        var (devolucion, nota, _) = NotaDeCredito();

        var primero = await Construir(nota);
        var segundo = await Construir(nota);

        _ = segundo.ExternalId.Should().Be(primero.ExternalId).And.Be(devolucion.Id.ToString());
        _ = segundo.PayloadJson.Should().Be(primero.PayloadJson);
    }

    [Fact]
    public async Task ConstruirAsync_Factura_SendsTheRucCustomerWithAddress()
    {
        var ruc = SunatTestData.RucValido();
        var venta = _e.Venta([_e.Linea(1, 50m)]);
        var comprobante = _e.Comprobante(venta, _e.SerieFactura, 50m, "6", ruc, "Clinica\nSAC", "Av. Peru 1");

        var borrador = await Construir(comprobante);

        _ = borrador.DocumentType.Should().Be("01");
        var cliente = Json(borrador).GetProperty("customer");
        _ = cliente.GetProperty("documentType").GetString().Should().Be("6");
        _ = cliente.GetProperty("documentNumber").GetString().Should().Be(ruc);
        _ = cliente.GetProperty("name").GetString().Should().Be("Clinica SAC");
        _ = cliente.GetProperty("address").GetString().Should().Be("Av. Peru 1");
    }

    [Fact]
    public async Task ConstruirAsync_IdentifiedBoleta_SendsTheCustomerWithoutAddress()
    {
        var venta = _e.Venta([_e.Linea(1, 50m)]);
        var comprobante = _e.Comprobante(venta, _e.SerieBoleta, 50m, "1", "45781236", "Jo", "Calle 1");

        var cliente = Json(await Construir(comprobante)).GetProperty("customer");

        _ = cliente.GetProperty("name").GetString().Should().Be("Jo.");
        _ = cliente.TryGetProperty("address", out _).Should().BeFalse();
    }

    [Fact]
    public async Task ConstruirAsync_BoletaWithRucOfWrongCheckDigit_OmitsTheCustomer()
    {
        var venta = _e.Venta([_e.Linea(1, 50m)]);
        var comprobante = _e.Comprobante(venta, _e.SerieBoleta, 50m, "6", SunatTestData.RucConDigitoErrado(), "Clinica SAC", "Av. Peru 1");

        var borrador = await Construir(comprobante);

        _ = borrador.EsValido.Should().BeTrue();
        _ = Json(borrador).TryGetProperty("customer", out _).Should().BeFalse();
    }

    [Fact]
    public async Task ConstruirAsync_BoletaWithDniOfWrongLength_OmitsTheCustomer()
    {
        var venta = _e.Venta([_e.Linea(1, 50m)]);
        var comprobante = _e.Comprobante(venta, _e.SerieBoleta, 50m, "1", "4578123", "Jo");

        _ = Json(await Construir(comprobante)).TryGetProperty("customer", out _).Should().BeFalse();
    }

    [Fact]
    public async Task ConstruirAsync_BoletaWithValidRuc_SendsTheCustomer()
    {
        var ruc = SunatTestData.RucValido();
        var venta = _e.Venta([_e.Linea(1, 50m)]);
        var comprobante = _e.Comprobante(venta, _e.SerieBoleta, 50m, "6", ruc, "Clinica SAC");

        var cliente = Json(await Construir(comprobante)).GetProperty("customer");

        _ = cliente.GetProperty("documentType").GetString().Should().Be("6");
        _ = cliente.GetProperty("documentNumber").GetString().Should().Be(ruc);
    }

    [Fact]
    public async Task ConstruirAsync_BranchWithCode0000_OmitsTheAddressButSendsNameAndCode()
    {
        _ = _e.Sucursal.ConfigurarFacturacion("0000", null);
        var venta = _e.Venta([_e.Linea(1, 50m)]);

        var branch = Json(await Construir(_e.Comprobante(venta, _e.SerieBoleta, 50m))).GetProperty("branch");

        _ = branch.GetProperty("name").GetString().Should().Be("Sede Centro");
        _ = branch.GetProperty("establishmentCode").GetString().Should().Be("0000");
        _ = branch.TryGetProperty("address", out _).Should().BeFalse();
    }

    [Fact]
    public async Task ConstruirAsync_BranchWithAnnexCode_SendsTheAddress()
    {
        _ = _e.Sucursal.ConfigurarFacturacion("0001", null);
        var venta = _e.Venta([_e.Linea(1, 50m)]);

        var branch = Json(await Construir(_e.Comprobante(venta, _e.SerieBoleta, 50m))).GetProperty("branch");

        _ = branch.GetProperty("address").GetString().Should().Be("Av. Arequipa 123, Lima");
        _ = branch.GetProperty("establishmentCode").GetString().Should().Be("0001");
    }

    [Fact]
    public async Task ConstruirAsync_ServiceLine_UsesZZQuantityOneAndTheServiceAffectation()
    {
        var catalogo = ServicioCatalogo.Create("Inyectable", 8m).Value!.ConTenant(_e.EmpresaId);
        _e.Catalogo.Add(catalogo);
        var servicio = VentaServicio.Create(catalogo.Id, Guid.NewGuid(), 8m, AfectacionIgv.Inafecto).Value!.ConTenant(_e.EmpresaId);
        var venta = _e.Venta([_e.Linea(1, 10m)], [servicio]);

        var lineas = Json(await Construir(_e.Comprobante(venta, _e.SerieBoleta, 18m))).GetProperty("lines").EnumerateArray().ToList();

        var linea = lineas.Should().ContainSingle(l => l.GetProperty("unitCode").GetString() == "ZZ").Subject;
        _ = linea.GetProperty("quantity").GetDecimal().Should().Be(1m);
        _ = linea.GetProperty("description").GetString().Should().Be("Inyectable");
        _ = linea.GetProperty("taxType").GetString().Should().Be(SunatTaxTypes.Unaffected);
    }

    [Fact]
    public async Task ConstruirAsync_PresentationStillMatchingTheCharge_IsBilledAsSold()
    {
        var presentacion = PresentacionVenta.Create(_e.Producto.Id, Guid.NewGuid(), "Blister x10", 10m, 9.9m).Value!.ConTenant(_e.EmpresaId);
        _e.Presentaciones.Add(presentacion);
        var venta = _e.Venta([_e.Linea(20, 0.99m, presentacionId: presentacion.Id, cantidadPresentacion: 2)]);

        var linea = Json(await Construir(_e.Comprobante(venta, _e.SerieBoleta, 19.8m))).GetProperty("lines")[0];

        _ = linea.GetProperty("quantity").GetDecimal().Should().Be(2m);
        _ = linea.GetProperty("unitPrice").GetDecimal().Should().Be(9.9m);
        _ = linea.GetProperty("description").GetString().Should().Be("Paracetamol 500mg - Blister x10");
    }

    [Fact]
    public async Task ConstruirAsync_PresentationWhosePriceChanged_FallsBackToBaseUnits()
    {
        var presentacion = PresentacionVenta.Create(_e.Producto.Id, Guid.NewGuid(), "Blister x10", 10m, 12m).Value!.ConTenant(_e.EmpresaId);
        _e.Presentaciones.Add(presentacion);
        var venta = _e.Venta([_e.Linea(20, 0.99m, presentacionId: presentacion.Id, cantidadPresentacion: 2)]);

        var linea = Json(await Construir(_e.Comprobante(venta, _e.SerieBoleta, 19.8m))).GetProperty("lines")[0];

        _ = linea.GetProperty("quantity").GetDecimal().Should().Be(20m);
        _ = linea.GetProperty("unitPrice").GetDecimal().Should().Be(0.99m);
    }

    [Fact]
    public async Task ConstruirAsync_LinesThatDoNotAddUpToTheDocument_FailWithStableCode()
    {
        var venta = _e.Venta([_e.Linea(1, 10m)]);

        var borrador = await Construir(_e.Comprobante(venta, _e.SerieBoleta, 11m));

        _ = borrador.EsValido.Should().BeFalse();
        _ = borrador.Error!.Code.Should().Be("Sunat.Total.NoCuadra");
        _ = borrador.ExternalId.Should().Be(venta.Id.ToString());
        _ = borrador.PayloadJson.Should().BeNull();
    }

    [Fact]
    public async Task ConstruirAsync_SaleOfAnotherCompany_IsNotFound()
    {
        var venta = _e.Venta([_e.Linea(1, 10m)]);
        _ = venta.ConTenant(Guid.NewGuid());

        var borrador = await Construir(_e.Comprobante(venta, _e.SerieBoleta, 10m));

        _ = borrador.Error!.Code.Should().Be("Sunat.Venta.NoEncontrada");
    }

    [Fact]
    public async Task ConstruirAsync_UnknownProduct_FailsWithStableCode()
    {
        var venta = _e.Venta([_e.Linea(1, 10m)]);
        _e.Lotes.Clear();

        var borrador = await Construir(_e.Comprobante(venta, _e.SerieBoleta, 10m));

        _ = borrador.Error!.Code.Should().Be("Sunat.Producto.NoEncontrado");
    }

    [Fact]
    public async Task ConstruirAsync_TicketSeries_IsNotSupported()
    {
        var venta = _e.Venta([_e.Linea(1, 10m)]);
        var serie = _e.Serie(TipoComprobante.Boleta, "B009");
        serie.Asignar(nameof(SunatSerieFiscal.TipoComprobante), TipoComprobante.Ticket);

        var borrador = await Construir(_e.Comprobante(venta, serie, 10m));

        _ = borrador.Error!.Code.Should().Be("Sunat.TipoComprobante.NoSoportado");
    }

    private (DevolucionCabecera Devolucion, SunatComprobanteEmitido Nota, SunatComprobanteEmitido Origen) NotaDeCredito(DateTime? fechaOrigen = null)
    {
        var gravado = _e.Linea(2, 11.8m);
        var exonerado = _e.Linea(3, 10m, AfectacionIgv.Exonerado);
        var venta = _e.Venta([gravado, exonerado]);
        var origen = _e.Comprobante(venta, _e.SerieBoleta, 53.6m, fecha: fechaOrigen, numero: 3);
        var nota = _e.Comprobante(venta, _e.SerieNotaB, 21.8m, numero: 9);
        var detalles = new List<DevolucionDetalle>
        {
            DevolucionDetalle.Create(gravado.Id, 1m, DestinoDevolucion.Cuarentena_DIGEMID).Value!,
            DevolucionDetalle.Create(exonerado.Id, 1m, DestinoDevolucion.Cuarentena_DIGEMID).Value!,
        };
        var devolucion = DevolucionCabecera.Create(origen.Id, nota.Id, Guid.NewGuid(), "07", "Producto\r\nvencido", DateTime.UtcNow, detalles).Value!.ConTenant(_e.EmpresaId);
        _e.Devoluciones.Add(devolucion);
        _e.DetallesDevolucion.AddRange(devolucion.Detalles);
        return (devolucion, nota, origen);
    }

    [Fact]
    public async Task ConstruirAsync_CreditNote_UsesTheReturnIdAndTheAffectationOfTheReturnedLines()
    {
        var (devolucion, nota, _) = NotaDeCredito();

        var borrador = await Construir(nota);

        _ = borrador.EsValido.Should().BeTrue();
        _ = borrador.ExternalId.Should().Be(devolucion.Id.ToString());
        _ = borrador.DocumentType.Should().Be("07");
        _ = borrador.Ruta.Should().Be(SunatRutas.CreditNotes);
        var json = Json(borrador);
        _ = json.GetProperty("reasonCode").GetString().Should().Be("07");
        _ = json.GetProperty("reason").GetString().Should().Be("Producto  vencido");
        var afectado = json.GetProperty("affectedDocument");
        _ = afectado.GetProperty("documentType").GetString().Should().Be("03");
        _ = afectado.GetProperty("series").GetString().Should().Be("B001");
        _ = afectado.GetProperty("number").GetInt32().Should().Be(3);
        var tipos = json.GetProperty("lines").EnumerateArray().Select(l => l.GetProperty("taxType").GetString()).ToList();
        _ = tipos.Should().BeEquivalentTo([SunatTaxTypes.Taxed, SunatTaxTypes.Exempt]);
    }

    [Fact]
    public async Task ConstruirAsync_CreditNoteOfADocumentIssuedBeforeBillingStarted_FailsInsteadOfWaitingForever()
    {
        var (_, nota, _) = NotaDeCredito(DateTime.UtcNow.AddDays(-60));

        var borrador = await Construir(nota, DateTime.UtcNow.AddDays(-30));

        _ = borrador.Error!.Code.Should().Be("Sunat.NotaCredito.OrigenNoEnviado");
    }

    [Fact]
    public async Task ConstruirAsync_CreditNoteOfAnOldDocumentThatWasSent_IsBuilt()
    {
        var (_, nota, origen) = NotaDeCredito(DateTime.UtcNow.AddDays(-60));
        _e.Envios.Add(SunatEnvio.Create(_e.EmpresaId, origen.Id, Guid.NewGuid().ToString(), SunatRutas.Invoices, "{}", "03", "B001", 3).Value!);

        var borrador = await Construir(nota, DateTime.UtcNow.AddDays(-30));

        _ = borrador.EsValido.Should().BeTrue();
    }

    [Fact]
    public async Task ConstruirAsync_CreditNoteWithoutReturn_FailsWithStableCode()
    {
        var (devolucion, nota, _) = NotaDeCredito();
        _ = _e.Devoluciones.Remove(devolucion);

        var borrador = await Construir(nota);

        _ = borrador.Error!.Code.Should().Be("Sunat.Devolucion.NoEncontrada");
        _ = borrador.ExternalId.Should().Be(nota.Id.ToString());
    }

    [Theory]
    [InlineData(TipoComprobante.Factura, "01")]
    [InlineData(TipoComprobante.Boleta, "03")]
    [InlineData(TipoComprobante.NotaCredito, "07")]
    [InlineData(TipoComprobante.Ticket, null)]
    [InlineData(TipoComprobante.NotaDebito, null)]
    [InlineData(TipoComprobante.Proforma, null)]
    [InlineData(null, null)]
    public void TipoSunat_EveryType_MapsOnlyTheTypesSofiaSends(TipoComprobante? tipo, string? esperado) =>
        SunatPayloadBuilder.TipoSunat(tipo).Should().Be(esperado);

    [Fact]
    public void Total_LinesWithFractions_RoundsEachLineAwayFromZero() =>
        SunatPayloadBuilder.Total([new SunatLine(null, "A", "NIU", 3m, 0.335m, SunatTaxTypes.Taxed), new SunatLine(null, "B", "NIU", 1m, 0.005m, SunatTaxTypes.Taxed)])
            .Should().Be(1.02m);
}
