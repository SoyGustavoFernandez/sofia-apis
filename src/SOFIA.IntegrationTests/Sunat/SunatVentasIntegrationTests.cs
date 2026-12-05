using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SOFIA.Application.CatalogoServicios.Commands.CreateServicioCatalogo;
using SOFIA.Application.Sunat;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;
using SOFIA.Infrastructure.Sunat;

namespace SOFIA.IntegrationTests.Sunat;

// Sales, returns and voids reaching the billing API through the outbox, against real SQL Server and the real processor
[Collection(SunatFacturacionCollection.Name)]
public class SunatVentasIntegrationTests(SunatWebAppFactory factory) : SunatIntegrationTestBase(factory)
{
    private static readonly int[] PesosRuc = [5, 4, 3, 2, 7, 6, 5, 4, 3, 2];

    private static string NuevoRuc()
    {
        var cuerpo = "20" + string.Concat(Enumerable.Range(0, 8).Select(_ => RandomNumberGenerator.GetInt32(10)));
        var digito = (11 - (cuerpo.Select((c, i) => (c - '0') * PesosRuc[i]).Sum() % 11)) switch
        {
            10 => 0,
            11 => 1,
            var d => d
        };
        var ruc = cuerpo + digito;
        _ = SunatRuc.EsValido(ruc).Should().BeTrue();
        return ruc;
    }

    private static JsonElement Cuerpo(RecordedSunatRequest request) => JsonDocument.Parse(request.Body).RootElement;

    private List<RecordedSunatRequest> Emisiones(EscenarioSunat e) =>
        [.. BillingApi.RequestsDe(e.ApiKey).Where(r => r.Method == HttpMethod.Post && r.Uri.AbsolutePath.EndsWith("/invoices", StringComparison.Ordinal))];

    [Fact]
    public async Task Venta_BoletaAccepted_SendsTheStoredPayloadOnceAndRecordsTheAnswer()
    {
        var e = await CrearEmpresaAsync();
        var loteId = await ProductoAsync(e, "Paracetamol 500mg", 12.5m);

        var venta = await VenderAsync(e, 30m, [Linea(loteId, 2m)]);
        var comprobante = await ComprobanteDeVentaAsync(venta.VentaId);
        var antes = await EnvioOpcionalAsync(comprobante.Id);
        await ProcesarColaAsync(e);
        await ProcesarColaAsync(e);

        _ = venta.Comprobante!.Numero.Should().Be("B001-00000001");
        _ = antes.Should().BeNull(because: "the sale only writes the outbox row, it never calls the billing API");
        var emision = Emisiones(e).Should().ContainSingle(because: "an accepted document is never sent again").Subject;
        _ = emision.ApiKey.Should().Be(e.ApiKey);
        _ = emision.ContentType.Should().StartWith("application/json");
        var json = Cuerpo(emision);
        _ = json.GetProperty("externalId").GetString().Should().Be(venta.VentaId.ToString());
        _ = json.GetProperty("documentType").GetString().Should().Be("03");
        _ = json.GetProperty("series").GetString().Should().Be("B001");
        _ = json.GetProperty("number").GetInt32().Should().Be(1);
        _ = json.GetProperty("branch").GetProperty("establishmentCode").GetString().Should().Be("0001");
        _ = json.TryGetProperty("customer", out _).Should().BeFalse(because: "an anonymous boleta leaves the customer out");
        _ = json.GetProperty("lines")[0].GetProperty("taxType").GetString().Should().Be("taxed");

        var documento = BillingApi.DocumentosDe(e.ApiKey).Should().ContainSingle().Subject;
        var envio = await EnvioAsync(comprobante.Id);
        _ = envio.Estado.Should().Be(EstadoEnvioSunat.Aceptado);
        _ = envio.ExternalId.Should().Be(venta.VentaId.ToString());
        _ = envio.DocumentoApiId.Should().Be(documento.Id);
        _ = envio.IntentosTotales.Should().Be(1);
        _ = envio.FullNumber.Should().Be("B001-1");
        _ = envio.DigestValue.Should().Be(documento.DigestValue);
        _ = envio.SunatCode.Should().Be("0");
        _ = envio.SentAtUtc.Should().NotBeNull();
        _ = envio.AcceptedAtUtc.Should().NotBeNull();
        _ = envio.PayloadJson.Should().Be(System.Text.Encoding.UTF8.GetString(emision.Body!));
        var aceptado = await ComprobanteDeVentaAsync(venta.VentaId);
        _ = aceptado.EstadoAceptacion.Should().Be(EstadoComprobanteSunat.Aceptado);
        _ = aceptado.HashFirmaDigital.Should().Be(documento.DigestValue);
        _ = (await StockAsync(loteId)).Should().Be(98m);
    }

    public static TheoryData<string, string> Caidas() => new()
    {
        { "timeout", "Sunat.Api.Timeout" },
        { "sin-conexion", "Sunat.Api.SinConexion" },
        { "503", "Service.Unavailable" },
    };

    [Theory]
    [MemberData(nameof(Caidas))]
    public async Task Venta_BillingApiTimesOutOrIsDown_KeepsTheSaleAndTheRetrySendsTheSameBodyWithoutDuplicates(string caida, string codigo)
    {
        var e = await CrearEmpresaAsync();
        var loteId = await ProductoAsync(e, "Ibuprofeno 400mg", 8m);
        var primera = true;
        BillingApi.Interceptor = async (request, cancellationToken) =>
        {
            if (!primera || request.Method != HttpMethod.Post)
            {
                return null;
            }

            primera = false;
            switch (caida)
            {
                case "timeout":
                    // The API stored the document but the answer never arrived, so only the same request may follow
                    _ = BillingApi.Registrar(request);
                    await Task.Delay(Timeout.Infinite, cancellationToken);
                    return null;
                case "sin-conexion":
                    throw new HttpRequestException("Connection refused");
                default:
                    return FakeSunatBillingApi.Problema(HttpStatusCode.ServiceUnavailable, codigo);
            }
        };

        var venta = await VenderAsync(e, 20m, [Linea(loteId, 2m)]);
        var comprobante = await ComprobanteDeVentaAsync(venta.VentaId);
        await ProcesarColaAsync(e);
        var fallido = await EnvioAsync(comprobante.Id);
        await ProcesarColaAsync(e);
        var enEspera = Emisiones(e).Count;

        var reintento = await e.Http.PostAsync($"/api/v1/sunat/comprobantes/{comprobante.Id}/reintentar", content: null);
        await ProcesarColaAsync(e);

        var persistida = await DbContext.Ventas.AsNoTracking().SingleAsync(v => v.Id == venta.VentaId);
        _ = persistida.Estado.Should().Be(EstadoVenta.Completada, because: "the sale never waits for the billing API");
        _ = (await StockAsync(loteId)).Should().Be(98m);
        _ = fallido.Estado.Should().Be(EstadoEnvioSunat.Pendiente);
        _ = fallido.UltimoCodigo.Should().Be(codigo);
        _ = fallido.Intentos.Should().Be(1);
        _ = fallido.DocumentoApiId.Should().BeNull();
        _ = fallido.ProximoIntentoUtc.Should().BeAfter(DateTime.UtcNow, because: "a transient failure backs off");
        _ = enEspera.Should().Be(1, because: "the backoff holds the document until its next attempt");
        _ = reintento.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var emisiones = Emisiones(e);
        _ = emisiones.Should().HaveCount(2);
        _ = emisiones[1].Body.Should().Equal(emisiones[0].Body, because: "the stored payload is resent byte for byte");
        _ = Cuerpo(emisiones[1]).GetProperty("externalId").GetString().Should().Be(venta.VentaId.ToString());
        _ = BillingApi.DocumentosDe(e.ApiKey).Should().ContainSingle(because: "the same externalId never bills the sale twice");
        var envio = await EnvioAsync(comprobante.Id);
        _ = envio.Estado.Should().Be(EstadoEnvioSunat.Aceptado);
        _ = envio.IntentosTotales.Should().Be(2);
    }

    [Fact]
    public async Task Venta_Factura_SendsTheRucCustomerAndRejectsAnInvalidRuc()
    {
        var e = await CrearEmpresaAsync();
        var loteId = await ProductoAsync(e, "Amoxicilina 500mg", 50m);
        var ruc = NuevoRuc();

        var invalida = await e.Http.PostAsJsonAsync("/api/v1/ventas", new
        {
            sesionId = e.SesionId,
            detalles = new[] { Linea(loteId, 1m) },
            pagos = new[] { new { metodoPago = MetodoPago.Efectivo, montoPagado = 50m } },
            tipoComprobante = TipoComprobante.Factura,
            clienteFactura = new { ruc = ruc[..10] + (char)('0' + ((ruc[10] - '0' + 1) % 10)), razonSocial = "Clinica Los Andes SAC" }
        });
        var venta = await VenderAsync(e, 50m, [Linea(loteId, 1m)], new
        {
            tipoComprobante = TipoComprobante.Factura,
            clienteFactura = new { ruc, razonSocial = "Clinica Los Andes SAC", direccion = "Av. Peru 123, Lima" }
        });
        await ProcesarColaAsync(e);

        _ = invalida.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        _ = (await invalida.Content.ReadAsStringAsync()).Should().Contain("CreateVentaCommand.ClienteFactura.Ruc");
        _ = venta.Comprobante!.Tipo.Should().Be(nameof(TipoComprobante.Factura));
        _ = venta.Comprobante.Numero.Should().Be("F001-00000001");
        _ = venta.Comprobante.ClienteNumeroDocumento.Should().Be(ruc);
        _ = venta.Comprobante.ClienteDireccion.Should().Be("Av. Peru 123, Lima");
        var json = Cuerpo(Emisiones(e).Should().ContainSingle().Subject);
        _ = json.GetProperty("documentType").GetString().Should().Be("01");
        _ = json.GetProperty("series").GetString().Should().Be("F001");
        var cliente = json.GetProperty("customer");
        _ = cliente.GetProperty("documentType").GetString().Should().Be("6");
        _ = cliente.GetProperty("documentNumber").GetString().Should().Be(ruc);
        _ = cliente.GetProperty("name").GetString().Should().Be("Clinica Los Andes SAC");
        _ = cliente.GetProperty("address").GetString().Should().Be("Av. Peru 123, Lima");
        _ = (await EnvioAsync((await ComprobanteDeVentaAsync(venta.VentaId)).Id)).Estado.Should().Be(EstadoEnvioSunat.Aceptado);
        _ = (await StockAsync(loteId)).Should().Be(99m, because: "the rejected request sold nothing");
    }

    [Fact]
    public async Task Venta_AnonymousBoletaAbove700_IsRejectedOnlyWhenTheCompanyBills()
    {
        var sinFacturacion = await CrearEmpresaAsync(facturacion: false);
        var loteLibre = await ProductoAsync(sinFacturacion, "Equipo nebulizador", 750m);
        var libre = await VenderAsync(sinFacturacion, 750m, [Linea(loteLibre, 1m)]);
        var e = await CrearEmpresaAsync();
        var loteId = await ProductoAsync(e, "Equipo nebulizador", 750m);

        var rechazada = await e.Http.PostAsJsonAsync("/api/v1/ventas", new
        {
            sesionId = e.SesionId,
            detalles = new[] { Linea(loteId, 1m) },
            pagos = new[] { new { metodoPago = MetodoPago.Efectivo, montoPagado = 750m } }
        });

        _ = libre.Comprobante!.Numero.Should().Be("B001-00000001");
        _ = rechazada.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        _ = (await rechazada.Content.ReadAsStringAsync()).Should().Contain("Venta.Boleta.ClienteRequerido");
        _ = (await StockAsync(loteId)).Should().Be(100m);
        _ = (await DbContext.Ventas.AsNoTracking().AnyAsync(v => v.SesionId == e.SesionId)).Should().BeFalse();
    }

    [Fact]
    public async Task Venta_MixedTaxedExemptAndUnaffectedBoleta_SplitsTheAmountsAndTheLines()
    {
        var e = await CrearEmpresaAsync();
        var gravado = await ProductoAsync(e, "Jarabe gravado", 11.8m);
        var exonerado = await ProductoAsync(e, "Producto exonerado", 10m, AfectacionIgv.Exonerado);
        var servicioId = (await Sender.Send(new CreateServicioCatalogoCommand("Toma de presion", 5m, AfectacionIgv: AfectacionIgv.Inafecto))).Value;

        var venta = await VenderAsync(e, 38.6m, [Linea(gravado, 2m), Linea(exonerado, 1m)], new { atencion = new { servicioId } });
        var emitido = await ComprobanteDeVentaAsync(venta.VentaId);
        await ProcesarColaAsync(e);

        _ = emitido.MontoTotalVenta.Should().Be(38.6m);
        _ = emitido.MontoGravadoIgv.Should().Be(20m);
        _ = emitido.MontoTotalIgv.Should().Be(3.6m);
        _ = emitido.MontoExonerado.Should().Be(10m);
        _ = emitido.MontoInafecto.Should().Be(5m);
        var lineas = Cuerpo(Emisiones(e).Should().ContainSingle().Subject).GetProperty("lines").EnumerateArray().ToList();
        _ = lineas.Select(l => l.GetProperty("taxType").GetString()).Should().BeEquivalentTo(["taxed", "exempt", "unaffected"]);
        var servicio = lineas.Should().ContainSingle(l => l.GetProperty("unitCode").GetString() == "ZZ").Subject;
        _ = servicio.GetProperty("taxType").GetString().Should().Be("unaffected");
        _ = servicio.GetProperty("unitPrice").GetDecimal().Should().Be(5m);
        var aceptado = await ComprobanteDeVentaAsync(venta.VentaId);
        _ = aceptado.EstadoAceptacion.Should().Be(EstadoComprobanteSunat.Aceptado);
        _ = (aceptado.MontoGravadoIgv, aceptado.MontoTotalIgv, aceptado.MontoExonerado, aceptado.MontoInafecto).Should().Be((20m, 3.6m, 10m, 5m));
    }

    [Fact]
    public async Task Devolucion_PartialReturnWithReason07_IssuesACreditNoteThatFollowsTheAffectationOfTheReturnedLines()
    {
        var e = await CrearEmpresaAsync();
        var gravado = await ProductoAsync(e, "Jarabe gravado", 11.8m);
        var exonerado = await ProductoAsync(e, "Producto exonerado", 10m, AfectacionIgv.Exonerado);
        var venta = await VenderAsync(e, 55.4m, [Linea(gravado, 3m), Linea(exonerado, 2m)]);
        await ProcesarColaAsync(e);
        var detalles = await DbContext.DetallesVenta.AsNoTracking().Where(d => d.VentaId == venta.VentaId).ToListAsync();
        var lotes = new Dictionary<Guid, Guid> { [gravado] = detalles.Single(d => d.LoteId == gravado).Id, [exonerado] = detalles.Single(d => d.LoteId == exonerado).Id };

        object Solicitud(string motivo)
        {
            return new
            {
                comprobanteOrigenId = venta.VentaId,
                motivoSunatCatalogo = motivo,
                sustentoDescriptivo = "Producto en mal estado",
                detalles = new[]
            {
                new { detalleVentaId = lotes[gravado], cantidadDevuelta = 1m, destinoFisicoLogico = DestinoDevolucion.Reingreso_Venta },
                new { detalleVentaId = lotes[exonerado], cantidadDevuelta = 1m, destinoFisicoLogico = DestinoDevolucion.Reingreso_Venta },
            },
                metodoReembolso = MetodoPago.Efectivo
            };
        }

        var motivoInvalido = await e.Http.PostAsJsonAsync("/api/v1/devoluciones", Solicitud("04"));
        var respuesta = await e.Http.PostAsJsonAsync("/api/v1/devoluciones", Solicitud("07"));
        var devolucionId = await respuesta.Content.ReadFromJsonAsync<Guid>();
        await ProcesarColaAsync(e);

        _ = motivoInvalido.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        _ = (await motivoInvalido.Content.ReadAsStringAsync()).Should().Contain("ProcesarDevolucionCommand.MotivoSunatCatalogo");
        _ = respuesta.StatusCode.Should().Be(HttpStatusCode.OK);
        var devolucion = await DbContext.Devoluciones.AsNoTracking().SingleAsync(d => d.Id == devolucionId);
        var nota = await DbContext.SUNATComprobantesEmitidos.AsNoTracking().SingleAsync(c => c.Id == devolucion.ComprobanteNcId);
        _ = (nota.MontoTotalVenta, nota.MontoGravadoIgv, nota.MontoTotalIgv, nota.MontoExonerado).Should().Be((21.8m, 10m, 1.8m, 10m));
        var envioNota = await EnvioAsync(nota.Id);
        _ = envioNota.Estado.Should().Be(EstadoEnvioSunat.Aceptado);
        _ = envioNota.ExternalId.Should().Be(devolucionId.ToString(), because: "the sale id already belongs to the boleta");
        _ = envioNota.Series.Should().Be("BC01");
        var pedido = BillingApi.RequestsDe(e.ApiKey).Should().ContainSingle(r => r.Uri.AbsolutePath.EndsWith("/credit-notes", StringComparison.Ordinal)).Subject;
        var json = JsonDocument.Parse(pedido.Body).RootElement;
        _ = json.GetProperty("reasonCode").GetString().Should().Be("07");
        _ = json.GetProperty("series").GetString().Should().Be("BC01");
        _ = json.GetProperty("affectedDocument").GetProperty("documentType").GetString().Should().Be("03");
        _ = json.GetProperty("affectedDocument").GetProperty("series").GetString().Should().Be("B001");
        _ = json.GetProperty("affectedDocument").GetProperty("number").GetInt32().Should().Be(1);
        _ = json.GetProperty("lines").EnumerateArray().Select(l => (l.GetProperty("taxType").GetString(), l.GetProperty("quantity").GetDecimal()))
            .Should().BeEquivalentTo([("taxed", 1m), ("exempt", 1m)]);
        _ = (await StockAsync(gravado)).Should().Be(98m);
        _ = (await EnvioAsync((await ComprobanteDeVentaAsync(venta.VentaId)).Id)).Estado.Should().Be(EstadoEnvioSunat.Aceptado, because: "a return never touches the boleta");
    }

    [Fact]
    public async Task Devolucion_FacturaWithoutAnActiveFCreditNoteSeries_IsRejectedUntilTheFSeriesIsActive()
    {
        var e = await CrearEmpresaAsync();
        var loteId = await ProductoAsync(e, "Amoxicilina 500mg", 40m);
        var venta = await VenderAsync(e, 40m, [Linea(loteId, 1m)], new
        {
            tipoComprobante = TipoComprobante.Factura,
            clienteFactura = new { ruc = NuevoRuc(), razonSocial = "Clinica Los Andes SAC" }
        });
        await ProcesarColaAsync(e);
        var detalleId = await DbContext.DetallesVenta.AsNoTracking().Where(d => d.VentaId == venta.VentaId).Select(d => d.Id).SingleAsync();
        var cuerpo = new
        {
            comprobanteOrigenId = venta.VentaId,
            motivoSunatCatalogo = "07",
            sustentoDescriptivo = "Devolucion parcial",
            detalles = new[] { new { detalleVentaId = detalleId, cantidadDevuelta = 1m, destinoFisicoLogico = DestinoDevolucion.Reingreso_Venta } }
        };

        _ = await DbContext.Database.ExecuteSqlAsync($"UPDATE SUNAT_Series_Fiscales SET Estado_Serie = 'Inactiva' WHERE Sucursal_ID = {e.SucursalId} AND Prefijo_Serie = 'FC01'");
        var sinSerieF = await e.Http.PostAsJsonAsync("/api/v1/devoluciones", cuerpo);
        _ = await DbContext.Database.ExecuteSqlAsync($"UPDATE SUNAT_Series_Fiscales SET Estado_Serie = 'Activa' WHERE Sucursal_ID = {e.SucursalId} AND Prefijo_Serie = 'FC01'");
        var conSerieF = await e.Http.PostAsJsonAsync("/api/v1/devoluciones", cuerpo);
        await ProcesarColaAsync(e);

        _ = sinSerieF.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        _ = (await sinSerieF.Content.ReadAsStringAsync()).Should().Contain("Devolucion.SerieNotaCredito.LetraNoCoincide");
        _ = conSerieF.StatusCode.Should().Be(HttpStatusCode.OK);
        var pedido = BillingApi.RequestsDe(e.ApiKey).Should().ContainSingle(r => r.Uri.AbsolutePath.EndsWith("/credit-notes", StringComparison.Ordinal)).Subject;
        var json = JsonDocument.Parse(pedido.Body).RootElement;
        _ = json.GetProperty("series").GetString().Should().Be("FC01");
        _ = json.GetProperty("affectedDocument").GetProperty("documentType").GetString().Should().Be("01");
        _ = json.GetProperty("affectedDocument").GetProperty("series").GetString().Should().Be("F001");
    }

    [Fact]
    public async Task AnularVenta_AcceptedBoleta_IsVoidedInSunatWithTheSaleIdAndEndsDadoDeBaja()
    {
        var e = await CrearEmpresaAsync();
        var (ventaId, comprobante) = await VentaAceptadaAsync(e);
        var documento = BillingApi.DocumentosDe(e.ApiKey).Single();

        var anulada = await e.Http.PutAsJsonAsync($"/api/v1/ventas/{ventaId}/anular", "Error de cobro");
        await ProcesarColaAsync(e);
        var solicitada = await EnvioAsync(comprobante.Id);
        var webhook = await WebhookAsync(e, EventoWebhook("void.accepted", $"baja-{ventaId}", null));
        var despierta = await EnvioAsync(comprobante.Id);
        await ProcesarColaAsync(e);

        _ = anulada.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var baja = BillingApi.RequestsDe(e.ApiKey).Should().ContainSingle(r => r.Uri.AbsolutePath.EndsWith("/voided", StringComparison.Ordinal)).Subject;
        var json = JsonDocument.Parse(baja.Body).RootElement;
        _ = json.GetProperty("externalId").GetString().Should().Be($"baja-{ventaId}");
        _ = json.GetProperty("documents")[0].GetProperty("documentId").GetGuid().Should().Be(documento.Id);
        _ = json.GetProperty("documents")[0].GetProperty("reason").GetString().Should().Be("Error de cobro");
        _ = solicitada.Estado.Should().Be(EstadoEnvioSunat.BajaEnCurso);
        _ = solicitada.EsBaja.Should().BeTrue();
        _ = solicitada.UltimoCodigo.Should().Be("Sunat.Baja.Solicitada");
        _ = solicitada.ProximoIntentoUtc.Should().BeAfter(DateTime.UtcNow);
        _ = webhook.StatusCode.Should().Be(HttpStatusCode.OK);
        _ = despierta.ProximoIntentoUtc.Should().BeOnOrBefore(DateTime.UtcNow, because: "the signed event wakes the void");
        var envio = await EnvioAsync(comprobante.Id);
        _ = envio.Estado.Should().Be(EstadoEnvioSunat.DadoDeBaja);
        _ = envio.ExternalId.Should().Be(ventaId.ToString());
        _ = (await ComprobanteDeVentaAsync(ventaId)).EstadoAceptacion.Should().Be(EstadoComprobanteSunat.Anulado);
        _ = BillingApi.RequestsDe(e.ApiKey).Count(r => r.Uri.AbsolutePath.EndsWith("/voided", StringComparison.Ordinal)).Should().Be(1);
    }

    [Fact]
    public async Task Worker_RealBackgroundService_SendsTheNewSaleWithoutAnyRequest()
    {
        var e = await CrearEmpresaAsync();
        var loteId = await ProductoAsync(e, "Paracetamol 500mg", 7m);
        var venta = await VenderAsync(e, 7m, [Linea(loteId, 1m)]);
        var comprobante = await ComprobanteDeVentaAsync(venta.VentaId);
        using var worker = new SunatEnvioWorker(
            Factory.Services.GetRequiredService<IServiceScopeFactory>(),
            Factory.Services.GetRequiredService<IOptions<SunatBillingOptions>>(),
            Factory.Services.GetRequiredService<ILogger<SunatEnvioWorker>>());

        await worker.StartAsync(CancellationToken.None);
        SunatEnvio? envio = null;
        var limite = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < limite && envio?.Estado != EstadoEnvioSunat.Aceptado)
        {
            await Task.Delay(250);
            envio = await EnvioOpcionalAsync(comprobante.Id);
        }

        await worker.StopAsync(CancellationToken.None);

        _ = envio.Should().NotBeNull();
        _ = envio.Estado.Should().Be(EstadoEnvioSunat.Aceptado);
        _ = Emisiones(e).Should().ContainSingle();
    }
}
