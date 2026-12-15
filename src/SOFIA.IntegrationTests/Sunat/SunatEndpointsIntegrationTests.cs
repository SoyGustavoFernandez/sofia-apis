using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Sunat.Common;
using SOFIA.Application.Sunat.Queries.GetConfiguracionSunat;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;

namespace SOFIA.IntegrationTests.Sunat;

// Status, files, retry, webhook and platform configuration endpoints over HTTP, the only coverage of their query handlers
[Collection(SunatFacturacionCollection.Name)]
public class SunatEndpointsIntegrationTests(SunatWebAppFactory factory) : SunatIntegrationTestBase(factory)
{
    private static async Task<string> CodigoAsync(HttpResponseMessage respuesta) =>
        (await respuesta.Content.ReadFromJsonAsync<Dictionary<string, object>>())!["code"].ToString()!;

    private List<RecordedSunatRequest> Archivos(EscenarioSunat e) =>
        [.. BillingApi.RequestsDe(e.ApiKey).Where(r => r.Method == HttpMethod.Get && r.Uri.Segments.Length > 5)];

    [Fact]
    public async Task Estado_AcceptedSale_ReturnsTheDeliveryAndPrintFormatWithoutAnyApiIdentifier()
    {
        var e = await CrearEmpresaAsync(formatoImpresion: FormatoImpresion.Ticket58);
        var (ventaId, comprobante) = await VentaAceptadaAsync(e);
        var documento = BillingApi.DocumentosDe(e.ApiKey).Single();

        var porVenta = await e.Http.GetAsync($"/api/v1/ventas/{ventaId}/sunat");
        var porComprobante = await e.Http.GetAsync($"/api/v1/sunat/comprobantes/{comprobante.Id}/estado");

        _ = porVenta.StatusCode.Should().Be(HttpStatusCode.OK);
        _ = porComprobante.StatusCode.Should().Be(HttpStatusCode.OK);
        var texto = await porVenta.Content.ReadAsStringAsync() + await porComprobante.Content.ReadAsStringAsync();
        _ = texto.Should().NotContain(e.ApiKey).And.NotContain(documento.Id.ToString(), because: "neither the key nor the billing API id leave the server");
        var venta = (await porVenta.Content.ReadFromJsonAsync<SunatEstadoVentaDto>())!;
        _ = venta.VentaId.Should().Be(ventaId);
        _ = venta.FacturacionHabilitada.Should().BeTrue();
        _ = venta.FormatoImpresion.Should().Be(FormatoImpresion.Ticket58);
        var estado = venta.Comprobantes.Should().ContainSingle().Subject;
        _ = (await porComprobante.Content.ReadFromJsonAsync<SunatEstadoComprobanteDto>()).Should().BeEquivalentTo(estado);
        _ = estado.ComprobanteId.Should().Be(comprobante.Id);
        _ = estado.TipoComprobante.Should().Be(TipoComprobante.Boleta);
        _ = estado.Serie.Should().Be("B001");
        _ = estado.Numero.Should().Be(1);
        _ = estado.NumeroCompleto.Should().Be("B001-1");
        _ = estado.EstadoComprobante.Should().Be(EstadoComprobanteSunat.Aceptado);
        _ = estado.EstadoEnvio.Should().Be(EstadoEnvioSunat.Aceptado);
        _ = estado.SunatCodigo.Should().Be("0");
        _ = estado.DigestValue.Should().Be(documento.DigestValue);
        _ = estado.Intentos.Should().Be(1);
        _ = estado.ProximoIntentoUtc.Should().BeNull(because: "a settled delivery is not queued");
        _ = estado.PuedeReintentar.Should().BeFalse();
        _ = estado.DocumentoDisponible.Should().BeTrue();
        _ = estado.FormatoImpresion.Should().Be(FormatoImpresion.Ticket58);
        _ = estado.FacturacionHabilitada.Should().BeTrue();
    }

    [Fact]
    public async Task Estado_SaleNotSentYetAndSaleWithSunatNotes_ShowsNoDeliveryAndThenObservado()
    {
        var e = await CrearEmpresaAsync();
        var loteId = await ProductoAsync(e, "Paracetamol 500mg", 5m);
        var venta = await VenderAsync(e, 5m, [Linea(loteId, 1m)]);
        var comprobante = await ComprobanteDeVentaAsync(venta.VentaId);

        var sinEnvio = await e.Http.GetFromJsonAsync<SunatEstadoComprobanteDto>($"/api/v1/sunat/comprobantes/{comprobante.Id}/estado");
        var pdfSinDocumento = await e.Http.GetAsync($"/api/v1/sunat/comprobantes/{comprobante.Id}/pdf");
        BillingApi.NotasIniciales = ["4287 - El precio unitario no coincide"];
        await ProcesarColaAsync(e);
        var observado = await e.Http.GetFromJsonAsync<SunatEstadoComprobanteDto>($"/api/v1/sunat/comprobantes/{comprobante.Id}/estado");

        _ = sinEnvio!.EstadoEnvio.Should().BeNull();
        _ = sinEnvio.EstadoComprobante.Should().Be(EstadoComprobanteSunat.NoEnviado);
        _ = sinEnvio.NumeroCompleto.Should().Be("B001-1");
        _ = sinEnvio.DocumentoDisponible.Should().BeFalse();
        _ = sinEnvio.PuedeReintentar.Should().BeFalse();
        _ = pdfSinDocumento.StatusCode.Should().Be(HttpStatusCode.Conflict);
        _ = (await CodigoAsync(pdfSinDocumento)).Should().Be("SunatArchivo.NoDisponible");
        _ = observado!.EstadoEnvio.Should().Be(EstadoEnvioSunat.Observado);
        _ = observado.EstadoComprobante.Should().Be(EstadoComprobanteSunat.Aceptado, because: "a document with notes is still accepted");
        _ = observado.Advertencias.Should().ContainSingle().Which.Should().Be(new SunatAdvertenciaDto("Sunat.Nota", "4287 - El precio unitario no coincide"));
    }

    [Fact]
    public async Task Pdf_EveryFormatDefaultAndInvalid_ProxiesTheRequestedFormatOrAnswers400()
    {
        var e = await CrearEmpresaAsync(formatoImpresion: FormatoImpresion.Ticket58);
        var (_, comprobante) = await VentaAceptadaAsync(e);
        var url = $"/api/v1/sunat/comprobantes/{comprobante.Id}/pdf";

        var a4 = await e.Http.GetAsync($"{url}?format=a4");
        var ticket80 = await e.Http.GetAsync($"{url}?format=ticket80");
        var ticket58 = await e.Http.GetAsync($"{url}?format=ticket58");
        var porDefecto = await e.Http.GetAsync(url);
        var mayusculas = await e.Http.GetAsync($"{url}?format=A4");
        var invalido = await e.Http.GetAsync($"{url}?format=carta");

        foreach (var respuesta in new[] { a4, ticket80, ticket58, porDefecto, mayusculas })
        {
            _ = respuesta.StatusCode.Should().Be(HttpStatusCode.OK);
            _ = respuesta.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
            _ = Encoding.UTF8.GetString(await respuesta.Content.ReadAsByteArrayAsync()).Should().StartWith("%PDF-");
        }

        _ = Archivos(e).Select(r => FakeSunatBillingApi.Formato(r.Uri)).Should()
            .Equal(["a4", "ticket80", "ticket58", "ticket58", "a4"], because: "no format takes the branch's one and the value is normalized");
        _ = invalido.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        _ = (await CodigoAsync(invalido)).Should().Be("SunatArchivo.Formato.Invalido");
        _ = Archivos(e).Should().HaveCount(5, because: "an invalid format never reaches the billing API");
        _ = Archivos(e).Should().OnlyContain(r => r.ApiKey == e.ApiKey);
    }

    [Fact]
    public async Task XmlAndCdr_AcceptedDocument_AreProxiedWithTheirTypeAndName()
    {
        var e = await CrearEmpresaAsync();
        var (_, comprobante) = await VentaAceptadaAsync(e);

        var xml = await e.Http.GetAsync($"/api/v1/sunat/comprobantes/{comprobante.Id}/xml");
        var cdr = await e.Http.GetAsync($"/api/v1/sunat/comprobantes/{comprobante.Id}/cdr");

        _ = xml.StatusCode.Should().Be(HttpStatusCode.OK);
        _ = xml.Content.Headers.ContentType!.MediaType.Should().Be("application/xml");
        _ = xml.Content.Headers.ContentDisposition!.FileNameStar.Should().Be("B001-1.xml");
        _ = (await xml.Content.ReadAsStringAsync()).Should().Be("<Invoice>B001-1</Invoice>");
        _ = cdr.StatusCode.Should().Be(HttpStatusCode.OK);
        _ = cdr.Content.Headers.ContentType!.MediaType.Should().Be("application/zip");
        _ = cdr.Content.Headers.ContentDisposition!.FileNameStar.Should().Be("R-B001-1.zip");
        _ = Archivos(e).Select(r => r.Uri.Segments[^1]).Should().Equal("xml", "cdr");
    }

    [Fact]
    public async Task Reintentar_FailedDelivery_RequeuesWithTheSameExternalIdButSettledOnesAreAConflict()
    {
        var e = await CrearEmpresaAsync();
        var loteId = await ProductoAsync(e, "Paracetamol 500mg", 6m);
        var rechazos = 1;
        BillingApi.Interceptor = (request, _) => Task.FromResult(request.Method == HttpMethod.Post && rechazos-- > 0
            ? FakeSunatBillingApi.Problema(HttpStatusCode.UnprocessableEntity, "Document.Lines.Invalid")
            : null);
        var venta = await VenderAsync(e, 6m, [Linea(loteId, 1m)]);
        var comprobante = await ComprobanteDeVentaAsync(venta.VentaId);
        await ProcesarColaAsync(e);
        var fallido = await e.Http.GetFromJsonAsync<SunatEstadoComprobanteDto>($"/api/v1/sunat/comprobantes/{comprobante.Id}/estado");
        await ProcesarColaAsync(e);
        var sinReintento = BillingApi.RequestsDe(e.ApiKey).Count;

        var reintento = await e.Http.PostAsync($"/api/v1/sunat/comprobantes/{comprobante.Id}/reintentar", content: null);
        var reencolado = await EnvioAsync(comprobante.Id);
        await ProcesarColaAsync(e);
        var otraVez = await e.Http.PostAsync($"/api/v1/sunat/comprobantes/{comprobante.Id}/reintentar", content: null);

        _ = fallido!.EstadoEnvio.Should().Be(EstadoEnvioSunat.Fallido);
        _ = fallido.UltimoCodigo.Should().Be("Document.Lines.Invalid");
        _ = fallido.PuedeReintentar.Should().BeTrue();
        _ = sinReintento.Should().Be(1, because: "a tax validation error is never retried by the worker");
        _ = reintento.StatusCode.Should().Be(HttpStatusCode.NoContent);
        _ = reencolado.Estado.Should().Be(EstadoEnvioSunat.Pendiente);
        _ = reencolado.UltimoCodigo.Should().BeNull();
        var emisiones = BillingApi.RequestsDe(e.ApiKey).Where(r => r.Method == HttpMethod.Post).ToList();
        _ = emisiones.Should().HaveCount(2);
        _ = emisiones[1].Body.Should().Equal(emisiones[0].Body, because: "the rebuilt payload of an unchanged sale is the same request");
        _ = (await EnvioAsync(comprobante.Id)).Estado.Should().Be(EstadoEnvioSunat.Aceptado);
        _ = otraVez.StatusCode.Should().Be(HttpStatusCode.Conflict);
        _ = (await CodigoAsync(otraVez)).Should().Be("SunatEnvio.Reintento.NoPermitido");
    }

    [Fact]
    public async Task Reintentar_RejectedBySunat_IsClosedAndNotRetryable()
    {
        var e = await CrearEmpresaAsync();
        BillingApi.EstadoInicial = FakeSunatBillingApi.Rejected;
        var loteId = await ProductoAsync(e, "Paracetamol 500mg", 6m);
        var venta = await VenderAsync(e, 6m, [Linea(loteId, 1m)]);
        var comprobante = await ComprobanteDeVentaAsync(venta.VentaId);
        await ProcesarColaAsync(e);

        var reintento = await e.Http.PostAsync($"/api/v1/sunat/comprobantes/{comprobante.Id}/reintentar", content: null);

        _ = (await EnvioAsync(comprobante.Id)).Estado.Should().Be(EstadoEnvioSunat.Rechazado);
        _ = (await ComprobanteDeVentaAsync(venta.VentaId)).EstadoAceptacion.Should().Be(EstadoComprobanteSunat.Rechazado);
        _ = reintento.StatusCode.Should().Be(HttpStatusCode.Conflict);
        _ = (await CodigoAsync(reintento)).Should().Be("SunatEnvio.Reintento.NoPermitido");
    }

    [Fact]
    public async Task Webhook_SignedEvent_WakesTheDeliveryAndOnlyAValidSignatureCounts()
    {
        var e = await CrearEmpresaAsync();
        var otra = await CrearEmpresaAsync();
        UsarEmpresa(e);
        BillingApi.EstadoInicial = FakeSunatBillingApi.Pending;
        var loteId = await ProductoAsync(e, "Paracetamol 500mg", 9m);
        var venta = await VenderAsync(e, 9m, [Linea(loteId, 1m)]);
        var comprobante = await ComprobanteDeVentaAsync(venta.VentaId);
        await ProcesarColaAsync(e);
        var enProceso = await EnvioAsync(comprobante.Id);
        var documento = BillingApi.DocumentosDe(e.ApiKey).Single();
        BillingApi.CambiarEstado(documento.Id, FakeSunatBillingApi.Accepted);
        var evento = EventoWebhook("document.accepted", venta.VentaId.ToString(), documento.Id);

        var otroSecreto = await WebhookAsync(e, evento, secreto: "whsec_" + Convert.ToHexString(RandomNumberGenerator.GetBytes(16)));
        var vencida = await WebhookAsync(e, evento, instante: DateTimeOffset.UtcNow.AddMinutes(-10));
        var sinFirma = await WebhookAsync(e, evento, firma: string.Empty);
        var secretoDeOtraEmpresa = await WebhookAsync(e, evento, secreto: otra.WebhookSecret);
        var sinCambios = await EnvioAsync(comprobante.Id);
        var malformado = await WebhookAsync(e, "[1,2,3]");
        var valido = await WebhookAsync(e, evento);
        var despierto = await EnvioAsync(comprobante.Id);
        await ProcesarColaAsync(e);
        var duplicado = await WebhookAsync(e, evento);
        var consultas = BillingApi.RequestsDe(e.ApiKey).Count;
        await ProcesarColaAsync(e);

        _ = enProceso.Estado.Should().Be(EstadoEnvioSunat.EnProceso);
        _ = enProceso.ProximoIntentoUtc.Should().BeAfter(DateTime.UtcNow);
        foreach (var rechazado in new[] { otroSecreto, vencida, sinFirma, secretoDeOtraEmpresa })
        {
            _ = rechazado.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            _ = (await CodigoAsync(rechazado)).Should().Be("SunatWebhook.Firma.Invalida");
        }

        _ = sinCambios.ProximoIntentoUtc.Should().Be(enProceso.ProximoIntentoUtc, because: "an unsigned event wakes nothing");
        _ = malformado.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        _ = (await CodigoAsync(malformado)).Should().Be("SunatWebhook.Cuerpo.Invalido");
        _ = valido.StatusCode.Should().Be(HttpStatusCode.OK);
        _ = despierto.ProximoIntentoUtc.Should().BeOnOrBefore(DateTime.UtcNow);
        _ = duplicado.StatusCode.Should().Be(HttpStatusCode.OK, because: "a repeated delivery is harmless");
        var envio = await EnvioAsync(comprobante.Id);
        _ = envio.Estado.Should().Be(EstadoEnvioSunat.Aceptado);
        _ = BillingApi.RequestsDe(e.ApiKey).Count.Should().Be(consultas, because: "the duplicate does not reopen an accepted delivery");
        _ = BillingApi.RequestsDe(e.ApiKey).Count(r => r.Method == HttpMethod.Post).Should().Be(1);
    }

    [Fact]
    public async Task ConfiguracionSunat_OnlyThePlatformOperatorSavesItAndTheSecretsNeverComeBack()
    {
        var operador = await CrearEmpresaAsync(facturacion: false);
        var cliente = await CrearEmpresaAsync(facturacion: false);
        UsarEmpresa(operador);
        var url = $"/api/v1/empresas/{cliente.EmpresaId}/facturacion-sunat";
        var apiKey = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        var secreto = "whsec_" + Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        var desde = DateTime.UtcNow.AddMinutes(-1);
        var cuerpo = new { apiKey, webhookSecret = secreto, habilitado = true, desdeUtc = desde };

        var leerSinMarca = await operador.Http.GetAsync(url);
        var guardarSinMarca = await operador.Http.PutAsJsonAsync(url, cuerpo);
        _ = await DbContext.Database.ExecuteSqlAsync($"UPDATE Seguridad_Cuentas SET Es_Admin_Plataforma = 1 WHERE Nombre_Usuario = {operador.Usuario}");
        CurrentUser.EsAdminPlataforma = true;
        var conEspacios = string.Join(' ', "con", "espacios");
        var invalida = await operador.Http.PutAsJsonAsync(url, new { apiKey = conEspacios, habilitado = true, desdeUtc = desde });
        var guardada = await operador.Http.PutAsJsonAsync(url, cuerpo);
        var leida = await operador.Http.GetAsync(url);
        var sinSecretos = await operador.Http.PutAsJsonAsync(url, new { habilitado = false, desdeUtc = desde });
        var actualizada = await operador.Http.GetFromJsonAsync<ConfiguracionSunatDto>(url);

        _ = leerSinMarca.StatusCode.Should().Be(HttpStatusCode.Forbidden, because: "being Admin of a company is not being the platform operator");
        _ = guardarSinMarca.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        _ = invalida.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        _ = (await CodigoAsync(invalida)).Should().Be("GuardarConfiguracionSunatCommand.ApiKey.Invalida");
        _ = guardada.StatusCode.Should().Be(HttpStatusCode.NoContent);
        _ = leida.StatusCode.Should().Be(HttpStatusCode.OK);
        var texto = await leida.Content.ReadAsStringAsync();
        _ = texto.Should().NotContain(apiKey).And.NotContain(secreto).And.NotContain("v1.").And.NotContain("v2.");
        var config = (await leida.Content.ReadFromJsonAsync<ConfiguracionSunatDto>())!;
        _ = config.Should().BeEquivalentTo(new ConfiguracionSunatDto(cliente.EmpresaId, true, true, config.DesdeUtc, true, true, true, $"/api/v1/webhooks/sunat/{cliente.EmpresaId}"));
        _ = config.DesdeUtc.Should().BeCloseTo(desde, TimeSpan.FromSeconds(1));
        var guardado = await DbContext.SUNATConfiguraciones.IgnoreQueryFilters().AsNoTracking().SingleAsync(c => c.TenantId == cliente.EmpresaId);
        _ = guardado.ApiKeyCifrada.Should().StartWith("v2.").And.NotContain(apiKey);
        _ = guardado.WebhookSecretCifrado.Should().StartWith("v2.").And.NotContain(secreto);
        _ = sinSecretos.StatusCode.Should().Be(HttpStatusCode.NoContent);
        _ = actualizada!.Habilitado.Should().BeFalse();
        _ = actualizada.TieneApiKey.Should().BeTrue(because: "a null key keeps the stored one");
        _ = actualizada.TieneWebhookSecret.Should().BeTrue();
        _ = (await DbContext.SUNATConfiguraciones.IgnoreQueryFilters().AsNoTracking().SingleAsync(c => c.TenantId == cliente.EmpresaId)).ApiKeyCifrada.Should().Be(guardado.ApiKeyCifrada);
    }

    [Fact]
    public async Task Endpoints_ComprobanteOfAnotherCompanyOrBranch_AreDeniedWithoutCallingTheBillingApi()
    {
        var e = await CrearEmpresaAsync();
        var (ventaId, comprobante) = await VentaAceptadaAsync(e);
        var ajena = await CrearEmpresaAsync();
        var otraSucursal = Sucursal.Create($"Suc{Guid.NewGuid():N}"[..20], "Av. Anexo 456", $"LIC{Guid.NewGuid():N}"[..10], null, e.EmpresaId).Value!;
        UsarEmpresa(e);
        _ = DbContext.Sucursales.Add(otraSucursal);
        _ = await DbContext.SaveChangesAsync();
        var empleadoAnexo = Empleado.Create(otraSucursal.Id, "Luis", "Rojas", "Diaz").Value!;
        _ = DbContext.Empleados.Add(empleadoAnexo);
        _ = await DbContext.SaveChangesAsync();
        var llamadas = BillingApi.RequestsDe(e.ApiKey).Count;
        string[] rutas = [$"/api/v1/sunat/comprobantes/{comprobante.Id}/estado", $"/api/v1/sunat/comprobantes/{comprobante.Id}/pdf", $"/api/v1/sunat/comprobantes/{comprobante.Id}/xml", $"/api/v1/sunat/comprobantes/{comprobante.Id}/cdr"];

        async Task<List<(HttpStatusCode Status, string Codigo)>> PedirTodoAsync(HttpClient http)
        {
            var respuestas = new List<HttpResponseMessage>();
            foreach (var ruta in rutas)
            {
                respuestas.Add(await http.GetAsync(ruta));
            }

            respuestas.Add(await http.PostAsync($"/api/v1/sunat/comprobantes/{comprobante.Id}/reintentar", content: null));
            respuestas.Add(await http.GetAsync($"/api/v1/ventas/{ventaId}/sunat"));
            var resultado = new List<(HttpStatusCode, string)>();
            foreach (var respuesta in respuestas)
            {
                resultado.Add((respuesta.StatusCode, await CodigoAsync(respuesta)));
            }

            return resultado;
        }

        UsarEmpresa(ajena);
        var otraEmpresa = await PedirTodoAsync(ajena.Http);
        UsarEmpresa(e.EmpresaId, otraSucursal.Id, empleadoAnexo.Id);
        var otraSede = await PedirTodoAsync(e.Http);

        List<(HttpStatusCode, string)> noEncontrado = [.. Enumerable.Repeat((HttpStatusCode.NotFound, "SunatComprobante.NotFound"), 5), (HttpStatusCode.NotFound, "Venta.NotFound")];
        List<(HttpStatusCode, string)> prohibido = [.. Enumerable.Repeat((HttpStatusCode.Forbidden, "SunatComprobante.Forbidden"), 5), (HttpStatusCode.Forbidden, "Venta.Forbidden")];
        _ = otraEmpresa.Should().Equal(noEncontrado, because: "another company must not even learn that the comprobante exists");
        _ = otraSede.Should().Equal(prohibido, because: "comprobantes are scoped to the branch of the sale like sales are");
        _ = BillingApi.RequestsDe(e.ApiKey).Count.Should().Be(llamadas);
        _ = BillingApi.RequestsDe(ajena.ApiKey).Should().BeEmpty();
        _ = (await EnvioAsync(comprobante.Id)).Estado.Should().Be(EstadoEnvioSunat.Aceptado, because: "the denied retry changed nothing");
    }
}
