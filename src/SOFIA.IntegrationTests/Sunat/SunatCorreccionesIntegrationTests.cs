using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;

namespace SOFIA.IntegrationTests.Sunat;

// What a person does after SUNAT rejects a document or no longer takes its void
[Collection(SunatFacturacionCollection.Name)]
public class SunatCorreccionesIntegrationTests(SunatWebAppFactory factory) : SunatIntegrationTestBase(factory)
{
    private static async Task<JsonElement> LeerAsync(HttpResponseMessage respuesta)
    {
        var texto = await respuesta.Content.ReadAsStringAsync();
        _ = respuesta.IsSuccessStatusCode.Should().BeTrue(because: texto);
        return JsonDocument.Parse(texto).RootElement;
    }

    private static async Task<string?> CodigoAsync(HttpResponseMessage respuesta) =>
        JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync()).RootElement.GetProperty("code").GetString();

    private static Task<HttpResponseMessage> ReemitirAsync(EscenarioSunat e, Guid comprobanteId, object? cliente = null) =>
        e.Http.PostAsJsonAsync($"/api/v1/sunat/comprobantes/{comprobanteId}/reemitir", new { cliente });

    private static Task<HttpResponseMessage> NotaAnulacionAsync(EscenarioSunat e, Guid comprobanteId) =>
        e.Http.PostAsync($"/api/v1/sunat/comprobantes/{comprobanteId}/nota-anulacion", null);

    private static async Task<List<JsonElement>> EstadoAsync(EscenarioSunat e, Guid ventaId) =>
        [.. (await LeerAsync(await e.Http.GetAsync($"/api/v1/ventas/{ventaId}/sunat"))).GetProperty("comprobantes").EnumerateArray()];

    private List<JsonElement> Pedidos(EscenarioSunat e, string ruta) =>
        [.. BillingApi.RequestsDe(e.ApiKey).Where(r => r.Uri.AbsolutePath.EndsWith(ruta, StringComparison.Ordinal)).Select(r => JsonDocument.Parse(r.Body).RootElement)];

    private Task<SunatComprobanteEmitido> ComprobanteAsync(Guid id) =>
        DbContext.SUNATComprobantesEmitidos.IgnoreQueryFilters().AsNoTracking().SingleAsync(c => c.Id == id);

    private async Task<(Guid VentaId, SunatComprobanteEmitido Comprobante)> VentaRechazadaAsync(EscenarioSunat e, object? extra = null, decimal cantidad = 1m, decimal precio = 50m)
    {
        var loteId = await ProductoAsync(e, "Amoxicilina 500mg", precio);
        var venta = await VenderAsync(e, precio * cantidad, [Linea(loteId, cantidad)], extra);
        BillingApi.EstadoInicial = FakeSunatBillingApi.Rejected;
        await ProcesarColaAsync(e);
        BillingApi.EstadoInicial = FakeSunatBillingApi.Accepted;
        var comprobante = await ComprobanteDeVentaAsync(venta.VentaId);
        _ = (await EnvioAsync(comprobante.Id)).Estado.Should().Be(EstadoEnvioSunat.Rechazado);
        return (venta.VentaId, comprobante);
    }

    private async Task<Guid> DevolverAsync(EscenarioSunat e, Guid ventaId, decimal cantidad)
    {
        var detalleId = await DbContext.DetallesVenta.AsNoTracking().Where(d => d.VentaId == ventaId).Select(d => d.Id).SingleAsync();
        var devolucionId = (await LeerAsync(await e.Http.PostAsJsonAsync("/api/v1/devoluciones", new
        {
            comprobanteOrigenId = ventaId,
            motivoSunatCatalogo = "07",
            sustentoDescriptivo = "Producto en mal estado",
            detalles = new[] { new { detalleVentaId = detalleId, cantidadDevuelta = cantidad, destinoFisicoLogico = DestinoDevolucion.Reingreso_Venta } },
            metodoReembolso = MetodoPago.Efectivo
        }))).GetGuid();
        return (await DbContext.Devoluciones.AsNoTracking().SingleAsync(d => d.Id == devolucionId)).ComprobanteNcId!.Value;
    }

    private async Task<(Guid VentaId, SunatComprobanteEmitido Comprobante)> BajaFueraDePlazoAsync(EscenarioSunat e)
    {
        var (ventaId, comprobante) = await VentaAceptadaAsync(e);
        BillingApi.Interceptor = (request, _) => Task.FromResult(request.Uri.AbsolutePath.EndsWith("/voided", StringComparison.Ordinal)
            ? FakeSunatBillingApi.Problema(HttpStatusCode.UnprocessableEntity, SunatEnvio.BajaFueraDePlazo)
            : null);
        _ = (await e.Http.PutAsJsonAsync($"/api/v1/ventas/{ventaId}/anular", "Error de cobro")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        await ProcesarColaAsync(e);
        return (ventaId, comprobante);
    }

    [Fact]
    public async Task Reemitir_RejectedFacturaWithACorrectedCustomer_IsAcceptedUnderTheNextNumberAndReplacesItOnlyOnce()
    {
        var e = await CrearEmpresaAsync();
        var (ventaId, rechazada) = await VentaRechazadaAsync(e, new
        {
            tipoComprobante = TipoComprobante.Factura,
            clienteFactura = new { ruc = NuevoRuc(), razonSocial = "Clinica Equivocada SAC", direccion = "Av. Peru 123, Lima" }
        });
        var ruc = NuevoRuc();
        var antes = await EstadoAsync(e, ventaId);

        var invalida = await ReemitirAsync(e, rechazada.Id, new { tipoDocumento = "6", numero = "20123456780", nombre = "Clinica Los Andes SAC" });
        var respuesta = await LeerAsync(await ReemitirAsync(e, rechazada.Id, new { tipoDocumento = "6", numero = ruc, nombre = " Clinica Los Andes SAC ", direccion = "Jr. Cusco 456, Lima" }));
        var repetida = await ReemitirAsync(e, rechazada.Id);
        await ProcesarColaAsync(e);
        await ProcesarColaAsync(e);

        _ = antes.Should().ContainSingle().Which.GetProperty("puedeReemitir").GetBoolean().Should().BeTrue();
        _ = invalida.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        _ = (await CodigoAsync(invalida)).Should().Be("SunatComprobante.Cliente.Invalido");
        _ = respuesta.GetProperty("numeroCompleto").GetString().Should().Be("F001-00000002");
        _ = repetida.StatusCode.Should().Be(HttpStatusCode.Conflict);
        _ = (await CodigoAsync(repetida)).Should().Be("SunatComprobante.Reemision.YaReemitido");

        var nuevoId = respuesta.GetProperty("comprobanteId").GetGuid();
        var pedidos = Pedidos(e, "/invoices");
        _ = pedidos.Should().HaveCount(2);
        _ = pedidos[1].GetProperty("externalId").GetString().Should().Be(nuevoId.ToString(), because: "the billing API answers the rejected document for the sale id");
        _ = pedidos[1].GetProperty("number").GetInt32().Should().Be(2);
        _ = pedidos[1].GetProperty("customer").GetProperty("documentNumber").GetString().Should().Be(ruc);
        _ = pedidos[1].GetProperty("customer").GetProperty("name").GetString().Should().Be("Clinica Los Andes SAC");
        _ = pedidos[1].GetProperty("lines").GetRawText().Should().Be(pedidos[0].GetProperty("lines").GetRawText());

        var estado = await EstadoAsync(e, ventaId);
        _ = estado.Should().HaveCount(2);
        _ = estado[0].GetProperty("reemplazado").GetBoolean().Should().BeTrue();
        _ = estado[0].GetProperty("puedeReemitir").GetBoolean().Should().BeFalse();
        _ = estado[1].GetProperty("estadoEnvio").GetInt32().Should().Be((int)EstadoEnvioSunat.Aceptado);
        _ = (await LeerAsync(await e.Http.GetAsync($"/api/v1/ventas/{ventaId}"))).GetRawText().Should().Contain("F001-00000002").And.NotContain("F001-00000001");
        _ = (await LeerAsync(await e.Http.GetAsync("/api/v1/ventas"))).GetRawText().Should().Contain("F001-00000002").And.NotContain("F001-00000001");

        var notaId = await DevolverAsync(e, ventaId, 1m);
        await ProcesarColaAsync(e);
        _ = Pedidos(e, "/credit-notes").Should().ContainSingle().Which.GetProperty("affectedDocument").GetProperty("number").GetInt32().Should().Be(2);
        _ = (await EnvioAsync(notaId)).Estado.Should().Be(EstadoEnvioSunat.Aceptado);
    }

    [Fact]
    public async Task Reemitir_RejectedBoletaWithAStoppedCreditNote_TheNoteFollowsTheNewBoletaByItself()
    {
        var e = await CrearEmpresaAsync();
        var (ventaId, rechazada) = await VentaRechazadaAsync(e, cantidad: 2m);
        BillingApi.Interceptor = (request, _) => Task.FromResult(request.Uri.AbsolutePath.EndsWith("/credit-notes", StringComparison.Ordinal)
            ? FakeSunatBillingApi.Problema(HttpStatusCode.Conflict, "Document.Affected.NotAccepted")
            : null);
        var notaId = await DevolverAsync(e, ventaId, 1m);
        await ProcesarColaAsync(e);
        var detenida = await EnvioAsync(notaId);
        BillingApi.Interceptor = null;

        _ = await LeerAsync(await ReemitirAsync(e, rechazada.Id));
        await ProcesarColaAsync(e);

        _ = detenida.Estado.Should().Be(EstadoEnvioSunat.Fallido);
        var nota = await EnvioAsync(notaId);
        _ = nota.Estado.Should().Be(EstadoEnvioSunat.Aceptado);
        _ = nota.ExternalId.Should().Be(detenida.ExternalId);
        _ = JsonDocument.Parse(nota.PayloadJson).RootElement.GetProperty("affectedDocument").GetProperty("number").GetInt32().Should().Be(2);
    }

    [Fact]
    public async Task Reemitir_RejectedCreditNote_IsIssuedAgainForTheSameReturnAndKeepsItsCustomer()
    {
        var e = await CrearEmpresaAsync();
        var (ventaId, _) = await VentaAceptadaAsync(e);
        var notaId = await DevolverAsync(e, ventaId, 1m);
        BillingApi.EstadoInicial = FakeSunatBillingApi.Rejected;
        await ProcesarColaAsync(e);
        BillingApi.EstadoInicial = FakeSunatBillingApi.Accepted;

        var conCliente = await ReemitirAsync(e, notaId, new { tipoDocumento = "1", numero = "12345678", nombre = "Persona Ficticia" });
        var nuevaId = (await LeerAsync(await ReemitirAsync(e, notaId))).GetProperty("comprobanteId").GetGuid();
        await ProcesarColaAsync(e);

        _ = (await CodigoAsync(conCliente)).Should().Be("SunatComprobante.Cliente.NoPermitido");
        var pedidos = Pedidos(e, "/credit-notes");
        _ = pedidos.Should().HaveCount(2);
        _ = pedidos[1].GetProperty("externalId").GetString().Should().Be(nuevaId.ToString());
        _ = pedidos[1].GetProperty("number").GetInt32().Should().Be(2);
        _ = pedidos[1].GetProperty("reasonCode").GetString().Should().Be("07");
        _ = (await EnvioAsync(nuevaId)).Estado.Should().Be(EstadoEnvioSunat.Aceptado);
        _ = (await DbContext.Devoluciones.IgnoreQueryFilters().AsNoTracking().SingleAsync(d => d.ComprobanteNcId == nuevaId)).ComprobanteNcId.Should().Be(nuevaId);
    }

    [Fact]
    public async Task Reemitir_AcceptedBoletaOrVoidedSale_IsAConflictAndTakesNoNumber()
    {
        var e = await CrearEmpresaAsync();
        var (_, aceptada) = await VentaAceptadaAsync(e);
        var (ventaId, rechazada) = await VentaRechazadaAsync(e);
        _ = (await e.Http.PutAsJsonAsync($"/api/v1/ventas/{ventaId}/anular", "Error de cobro")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var deAceptada = await ReemitirAsync(e, aceptada.Id);
        var deAnulada = await ReemitirAsync(e, rechazada.Id);

        _ = deAceptada.StatusCode.Should().Be(HttpStatusCode.Conflict);
        _ = (await CodigoAsync(deAnulada)).Should().Be("SunatComprobante.Reemision.NoPermitida");
        _ = (await DbContext.SUNATSeriesFiscales.IgnoreQueryFilters().AsNoTracking().SingleAsync(s => s.Id == rechazada.SerieId)).CorrelativoActual.Should().Be(2);
    }

    [Fact]
    public async Task NotaAnulacion_VoidPastTheDeadline_IssuesOneFullCreditNoteWithReason01AndNeverAsksForTheVoidAgain()
    {
        var e = await CrearEmpresaAsync();
        var (ventaId, comprobante) = await BajaFueraDePlazoAsync(e);
        var antes = (await EstadoAsync(e, ventaId)).Single();

        var notaId = (await LeerAsync(await NotaAnulacionAsync(e, comprobante.Id))).GetProperty("comprobanteId").GetGuid();
        var repetida = await NotaAnulacionAsync(e, comprobante.Id);
        await ProcesarColaAsync(e);
        await ProcesarColaAsync(e);

        _ = antes.GetProperty("puedeEmitirNotaAnulacion").GetBoolean().Should().BeTrue();
        _ = repetida.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var pedido = Pedidos(e, "/credit-notes").Should().ContainSingle().Subject;
        _ = pedido.GetProperty("externalId").GetString().Should().Be(notaId.ToString());
        _ = pedido.GetProperty("series").GetString().Should().Be("BC01");
        _ = pedido.GetProperty("reasonCode").GetString().Should().Be("01");
        _ = pedido.GetProperty("reason").GetString().Should().Be("Error de cobro");
        _ = pedido.GetProperty("affectedDocument").GetProperty("number").GetInt32().Should().Be(comprobante.NumeroCorrelativo);
        var nota = await ComprobanteAsync(notaId);
        _ = nota.MontoTotalVenta.Should().Be(comprobante.MontoTotalVenta);
        _ = nota.EstadoAceptacion.Should().Be(EstadoComprobanteSunat.Aceptado);
        _ = Pedidos(e, "/voided").Should().ContainSingle(because: "the credit note settled it");
        var origen = await EnvioAsync(comprobante.Id);
        _ = origen.Estado.Should().Be(EstadoEnvioSunat.Aceptado);
        _ = origen.UltimoCodigo.Should().Be(SunatEnvio.AnuladoConNota);
        _ = (await ComprobanteAsync(comprobante.Id)).EstadoAceptacion.Should().Be(EstadoComprobanteSunat.Anulado);
    }

    [Fact]
    public async Task NotaAnulacion_RejectedBySunat_CanBeIssuedAgain()
    {
        var e = await CrearEmpresaAsync();
        var (_, comprobante) = await BajaFueraDePlazoAsync(e);
        var notaId = (await LeerAsync(await NotaAnulacionAsync(e, comprobante.Id))).GetProperty("comprobanteId").GetGuid();
        BillingApi.EstadoInicial = FakeSunatBillingApi.Rejected;
        await ProcesarColaAsync(e);
        BillingApi.EstadoInicial = FakeSunatBillingApi.Accepted;

        var nuevaId = (await LeerAsync(await ReemitirAsync(e, notaId))).GetProperty("comprobanteId").GetGuid();
        await ProcesarColaAsync(e);

        _ = (await EnvioAsync(nuevaId)).Estado.Should().Be(EstadoEnvioSunat.Aceptado);
        _ = Pedidos(e, "/credit-notes").Select(p => p.GetProperty("reasonCode").GetString()).Should().Equal("01", "01");
    }

    [Fact]
    public async Task NotaAnulacion_WithoutAnActiveSeriesOrWithoutALateVoid_ChangesNothing()
    {
        var e = await CrearEmpresaAsync();
        var (_, vigente) = await VentaAceptadaAsync(e);
        var (_, comprobante) = await BajaFueraDePlazoAsync(e);
        _ = await DbContext.Database.ExecuteSqlAsync($"UPDATE SUNAT_Series_Fiscales SET Estado_Serie = 'Inactiva' WHERE Sucursal_ID = {e.SucursalId} AND Prefijo_Serie = 'BC01'");

        var sinSerie = await NotaAnulacionAsync(e, comprobante.Id);
        var noAnulada = await NotaAnulacionAsync(e, vigente.Id);

        _ = (await CodigoAsync(sinSerie)).Should().Be("SunatComprobante.Serie.NoActiva");
        _ = (await CodigoAsync(noAnulada)).Should().Be("SunatEnvio.NotaAnulacion.NoPermitida");
        _ = (await EnvioAsync(comprobante.Id)).RequiereNotaDeAnulacion.Should().BeTrue();
    }
}
