using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Sunat.Commands.GuardarConfiguracionSunat;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;

namespace SOFIA.IntegrationTests.Sunat;

// The whole path without fakes: POS sale, outbox, sunat-billing-api and the answer of SUNAT Beta
[Collection(SunatApiRealCollection.Name)]
[Trait("Category", "SunatApiReal")]
public class SunatApiRealTests(SunatApiRealFactory factory) : SunatIntegrationTestBase(factory)
{
    private static readonly TimeSpan EsperaMaxima = TimeSpan.FromMinutes(2);

    private static string Variable(string nombre) => Environment.GetEnvironmentVariable(nombre)!;

    // Beta takes a self-signed certificate, the billing API only checks that it names the RUC
    private static string Certificado(string ruc, string clave)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest($"CN=EMPRESA DE PRUEBA, OU={ruc}", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificado = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
        return Convert.ToBase64String(certificado.Export(X509ContentType.Pfx, clave));
    }

    // A new issuer per test, so its series and numbers never collide with other runs in the shared Beta
    private async Task<EscenarioSunat> CrearEmpresaConectadaAsync()
    {
        var e = await CrearEmpresaAsync();
        var ruc = NuevoRuc();
        var clave = Convert.ToHexString(RandomNumberGenerator.GetBytes(12));
        using var http = new HttpClient { BaseAddress = new Uri(Variable(SunatApiRealFactAttribute.UrlVariable)) };
        http.DefaultRequestHeaders.Add("X-Platform-Key", Variable(SunatApiRealFactAttribute.PlatformKeyVariable));
        object empresa = new
        {
            ruc,
            legalName = "BOTICA DE PRUEBA S.A.C.",
            address = new { ubigeo = "150101", department = "LIMA", province = "LIMA", district = "LIMA", addressLine = "AV. PRUEBA 123", establishmentCode = "0000" },
            sol = new { user = Variable(SunatApiRealFactAttribute.SolUserVariable), password = Variable(SunatApiRealFactAttribute.SolPasswordVariable) },
            certificate = new { pfxBase64 = Certificado(ruc, clave), password = clave }
        };
        var alta = await http.PostAsJsonAsync("api/v1/tenants", empresa);

        // The billing API limits how many companies are registered per minute
        for (var intentos = 0; alta.StatusCode == HttpStatusCode.TooManyRequests && intentos < 7; intentos++)
        {
            await Task.Delay(TimeSpan.FromSeconds(10));
            alta = await http.PostAsJsonAsync("api/v1/tenants", empresa);
        }

        var texto = await alta.Content.ReadAsStringAsync();
        _ = alta.IsSuccessStatusCode.Should().BeTrue(because: texto);
        var apiKey = JsonDocument.Parse(texto).RootElement.GetProperty("apiKey").GetString()!;

        CurrentUser.EsAdminPlataforma = true;
        var guardada = await Sender.Send(new GuardarConfiguracionSunatCommand(e.EmpresaId, apiKey, null, true, DateTime.UtcNow.AddMinutes(-5)));
        CurrentUser.EsAdminPlataforma = false;
        _ = guardada.IsSuccess.Should().BeTrue();
        DbContext.ChangeTracker.Clear();
        return e with { ApiKey = apiKey };
    }

    // Runs the queue like the worker does, without waiting for its backoff
    private async Task<SunatEnvio> EsperarAsync(EscenarioSunat e, Guid comprobanteId, EstadoEnvioSunat esperado)
    {
        var limite = DateTime.UtcNow + EsperaMaxima;
        while (true)
        {
            await ProcesarColaAsync(e);
            var envio = await EnvioAsync(comprobanteId);
            if (envio.Estado == esperado || envio.Estado is EstadoEnvioSunat.Fallido or EstadoEnvioSunat.Rechazado || DateTime.UtcNow > limite)
            {
                _ = envio.Estado.Should().Be(esperado, because: $"{envio.UltimoCodigo} {envio.SunatCode} {envio.SunatMessage} {envio.PayloadJson}");
                return envio;
            }

            await Task.Delay(TimeSpan.FromSeconds(2));
            _ = await DbContext.SUNATEnvios.IgnoreQueryFilters().Where(x => x.Id == envio.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.ProximoIntentoUtc, DateTime.UtcNow.AddSeconds(-1)));
        }
    }

    private async Task<SunatComprobanteEmitido> DevolverAsync(EscenarioSunat e, Guid ventaId, decimal cantidad)
    {
        var detalles = await DbContext.DetallesVenta.AsNoTracking().Where(d => d.VentaId == ventaId).Select(d => d.Id).ToListAsync();
        var respuesta = await e.Http.PostAsJsonAsync("/api/v1/devoluciones", new
        {
            comprobanteOrigenId = ventaId,
            motivoSunatCatalogo = "07",
            sustentoDescriptivo = "Producto en mal estado",
            detalles = detalles.Select(id => new { detalleVentaId = id, cantidadDevuelta = cantidad, destinoFisicoLogico = DestinoDevolucion.Reingreso_Venta }),
            metodoReembolso = MetodoPago.Efectivo
        });
        var texto = await respuesta.Content.ReadAsStringAsync();
        _ = respuesta.IsSuccessStatusCode.Should().BeTrue(because: texto);
        var devolucionId = JsonDocument.Parse(texto).RootElement.GetGuid();
        var devolucion = await DbContext.Devoluciones.AsNoTracking().SingleAsync(d => d.Id == devolucionId);
        return await DbContext.SUNATComprobantesEmitidos.AsNoTracking().SingleAsync(c => c.Id == devolucion.ComprobanteNcId);
    }

    [SunatApiRealFact]
    public async Task Boleta_MixedTaxesThenPartialReturn_BothAreAcceptedAndTheFilesDownload()
    {
        var e = await CrearEmpresaConectadaAsync();
        var gravado = await ProductoAsync(e, "Jarabe gravado", 11.8m);
        var exonerado = await ProductoAsync(e, "Producto exonerado", 10m, AfectacionIgv.Exonerado);

        var venta = await VenderAsync(e, 55.4m, [Linea(gravado, 3m), Linea(exonerado, 2m)]);
        var boleta = await ComprobanteDeVentaAsync(venta.VentaId);
        var envio = await EsperarAsync(e, boleta.Id, EstadoEnvioSunat.Aceptado);
        var nota = await DevolverAsync(e, venta.VentaId, 1m);
        var envioNota = await EsperarAsync(e, nota.Id, EstadoEnvioSunat.Aceptado);

        _ = envio.SunatCode.Should().Be("0");
        _ = envioNota.SunatCode.Should().Be("0");
        foreach (var (archivo, tipo) in new[] { ("pdf?format=ticket80", "application/pdf"), ("xml", "application/xml"), ("cdr", "application/zip") })
        {
            var descarga = await e.Http.GetAsync($"/api/v1/sunat/comprobantes/{boleta.Id}/{archivo}");
            _ = descarga.StatusCode.Should().Be(HttpStatusCode.OK, because: archivo);
            _ = descarga.Content.Headers.ContentType!.MediaType.Should().Be(tipo);
            _ = (await descarga.Content.ReadAsByteArrayAsync()).Should().NotBeEmpty();
        }
    }

    [SunatApiRealFact]
    public async Task Factura_ThenPartialReturn_BothAreAccepted()
    {
        var e = await CrearEmpresaConectadaAsync();
        var loteId = await ProductoAsync(e, "Amoxicilina 500mg", 50m);

        var venta = await VenderAsync(e, 100m, [Linea(loteId, 2m)], new
        {
            tipoComprobante = TipoComprobante.Factura,
            clienteFactura = new { ruc = NuevoRuc(), razonSocial = "Clinica Los Andes SAC", direccion = "Av. Peru 123, Lima" }
        });
        var factura = await ComprobanteDeVentaAsync(venta.VentaId);
        _ = await EsperarAsync(e, factura.Id, EstadoEnvioSunat.Aceptado);
        var nota = await DevolverAsync(e, venta.VentaId, 1m);
        var envioNota = await EsperarAsync(e, nota.Id, EstadoEnvioSunat.Aceptado);

        _ = envioNota.Series.Should().Be("FC01");
    }

    [SunatApiRealFact]
    public async Task Boleta_DiscountedLine_IsAcceptedForTheChargedAmount()
    {
        var e = await CrearEmpresaConectadaAsync();
        var loteId = await ProductoAsync(e, "Vitamina C", 9.99m);
        CurrentUser.Admin = true;

        var venta = await VenderAsync(e, 30m, [new { loteId, cantidad = 3m, descuentoPorcentaje = 10m, descuentoMotivo = "Cliente frecuente" }]);
        var boleta = await ComprobanteDeVentaAsync(venta.VentaId);
        var envio = await EsperarAsync(e, boleta.Id, EstadoEnvioSunat.Aceptado);

        _ = boleta.MontoTotalVenta.Should().Be(26.97m);
        _ = JsonDocument.Parse(envio.PayloadJson).RootElement.GetProperty("lines")[0].GetProperty("unitPrice").GetDecimal().Should().Be(8.99m);
    }

    // Beta accepts almost anything, so the rejection is written by hand and the rest of the path is real
    [SunatApiRealFact]
    public async Task Reemitir_FacturaMarkedAsRejected_IsAcceptedUnderTheNextNumber()
    {
        var e = await CrearEmpresaConectadaAsync();
        var loteId = await ProductoAsync(e, "Amoxicilina 500mg", 50m);
        var venta = await VenderAsync(e, 50m, [Linea(loteId, 1m)], new
        {
            tipoComprobante = TipoComprobante.Factura,
            clienteFactura = new { ruc = NuevoRuc(), razonSocial = "Clinica Equivocada SAC" }
        });
        var factura = await ComprobanteDeVentaAsync(venta.VentaId);
        _ = await EsperarAsync(e, factura.Id, EstadoEnvioSunat.Aceptado);
        _ = await DbContext.SUNATEnvios.IgnoreQueryFilters().Where(x => x.ComprobanteId == factura.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Estado, EstadoEnvioSunat.Rechazado));

        var respuesta = await e.Http.PostAsJsonAsync($"/api/v1/sunat/comprobantes/{factura.Id}/reemitir", new { cliente = new { tipoDocumento = "6", numero = NuevoRuc(), nombre = "Clinica Los Andes SAC" } });
        var texto = await respuesta.Content.ReadAsStringAsync();
        _ = respuesta.IsSuccessStatusCode.Should().BeTrue(because: texto);
        var envio = await EsperarAsync(e, JsonDocument.Parse(texto).RootElement.GetProperty("comprobanteId").GetGuid(), EstadoEnvioSunat.Aceptado);

        _ = envio.Number.Should().Be(2);
    }

    // The deadline cannot be reached with a document of today, so only the answer of the void is written by hand
    [SunatApiRealFact]
    public async Task NotaAnulacion_MixedTaxesBoleta_IsAcceptedWithReason01()
    {
        var e = await CrearEmpresaConectadaAsync();
        var gravado = await ProductoAsync(e, "Jarabe gravado", 11.8m);
        var exonerado = await ProductoAsync(e, "Producto exonerado", 10m, AfectacionIgv.Exonerado);
        var venta = await VenderAsync(e, 55.4m, [Linea(gravado, 3m), Linea(exonerado, 2m)]);
        var boleta = await ComprobanteDeVentaAsync(venta.VentaId);
        _ = await EsperarAsync(e, boleta.Id, EstadoEnvioSunat.Aceptado);
        _ = (await e.Http.PutAsJsonAsync($"/api/v1/ventas/{venta.VentaId}/anular", "Error de cobro")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        _ = await DbContext.SUNATEnvios.IgnoreQueryFilters().Where(x => x.ComprobanteId == boleta.Id).ExecuteUpdateAsync(s => s
            .SetProperty(x => x.Estado, EstadoEnvioSunat.Fallido).SetProperty(x => x.EsBaja, true).SetProperty(x => x.UltimoCodigo, SunatEnvio.BajaFueraDePlazo));

        var respuesta = await e.Http.PostAsync($"/api/v1/sunat/comprobantes/{boleta.Id}/nota-anulacion", null);
        var texto = await respuesta.Content.ReadAsStringAsync();
        _ = respuesta.IsSuccessStatusCode.Should().BeTrue(because: texto);
        var nota = await EsperarAsync(e, JsonDocument.Parse(texto).RootElement.GetProperty("comprobanteId").GetGuid(), EstadoEnvioSunat.Aceptado);

        _ = nota.SunatCode.Should().Be("0");
        _ = nota.PayloadJson.Should().Contain("\"reasonCode\":\"01\"");
        _ = (await EnvioAsync(boleta.Id)).Estado.Should().Be(EstadoEnvioSunat.Aceptado);
    }

    [SunatApiRealFact]
    public async Task AnularVenta_AcceptedBoletaAndFactura_BothEndVoidedInSunat()
    {
        var e = await CrearEmpresaConectadaAsync();
        var loteId = await ProductoAsync(e, "Paracetamol 500mg", 12.5m);
        var boleta = await VenderAsync(e, 12.5m, [Linea(loteId, 1m)]);
        var factura = await VenderAsync(e, 12.5m, [Linea(loteId, 1m)], new
        {
            tipoComprobante = TipoComprobante.Factura,
            clienteFactura = new { ruc = NuevoRuc(), razonSocial = "Clinica Los Andes SAC" }
        });

        foreach (var ventaId in new[] { boleta.VentaId, factura.VentaId })
        {
            var comprobante = await ComprobanteDeVentaAsync(ventaId);
            _ = await EsperarAsync(e, comprobante.Id, EstadoEnvioSunat.Aceptado);
            var anulada = await e.Http.PutAsJsonAsync($"/api/v1/ventas/{ventaId}/anular", "Error de cobro");
            _ = anulada.StatusCode.Should().Be(HttpStatusCode.NoContent);
            _ = await EsperarAsync(e, comprobante.Id, EstadoEnvioSunat.DadoDeBaja);
        }
    }
}
