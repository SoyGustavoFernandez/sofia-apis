using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Sunat;
using SOFIA.Application.Sunat.Commands.GuardarConfiguracionSunat;
using SOFIA.Application.Sunat.Envios;
using SOFIA.Application.Ventas.Commands.CreateVenta;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;
using SOFIA.Infrastructure.Persistence;
using SOFIA.IntegrationTests.Infrastructure;

namespace SOFIA.IntegrationTests.Sunat;

// Shared arrangement of the billing flow tests: real endpoints, handlers and SQL Server, the billing API is the fake of the factory
public abstract class SunatIntegrationTestBase : IDisposable
{
    private static readonly int[] PesosRuc = [5, 4, 3, 2, 7, 6, 5, 4, 3, 2];

    protected readonly SunatWebAppFactory Factory;
    protected readonly ISender Sender;
    protected readonly ApplicationDbContext DbContext;
    protected readonly TestCurrentUser CurrentUser;
    private readonly IServiceScope _scope;

    protected SunatIntegrationTestBase(SunatWebAppFactory factory)
    {
        Factory = factory;
        CurrentUser = factory.CurrentUser;
        CurrentUser.Empresa = null;
        CurrentUser.Empleado = null;
        CurrentUser.Sucursal = null;
        CurrentUser.Admin = false;
        CurrentUser.EsAdminPlataforma = false;
        factory.BillingApi.Reiniciar();
        _scope = factory.Services.CreateScope();
        Sender = _scope.ServiceProvider.GetRequiredService<ISender>();
        DbContext = _scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    }

    internal FakeSunatBillingApi BillingApi => Factory.BillingApi;

    public void Dispose()
    {
        _scope.Dispose();
        GC.SuppressFinalize(this);
    }

    // A fictional RUC with a correct check digit
    protected static string NuevoRuc()
    {
        var cuerpo = "20" + string.Concat(Enumerable.Range(0, 8).Select(_ => RandomNumberGenerator.GetInt32(10)));
        var resto = 11 - (cuerpo.Select((c, i) => (c - '0') * PesosRuc[i]).Sum() % 11);
        var ruc = cuerpo + (resto % 10);
        _ = SunatRuc.EsValido(ruc).Should().BeTrue();
        return ruc;
    }

    // Signs up a company through the real sign-up, adds B/F series and an open drawer, and stores its billing credentials
    protected async Task<EscenarioSunat> CrearEmpresaAsync(bool facturacion = true, string? codigoEstablecimiento = "0001", string formatoImpresion = FormatoImpresion.Ticket80)
    {
        CurrentUser.Empresa = null;
        var usuario = $"sunat_{Guid.NewGuid():N}"[..20];
        var registro = await Sender.Send(RegistroEmpresaBuilder.Nuevo(usuario));
        _ = registro.IsSuccess.Should().BeTrue();

        var cuenta = await DbContext.Cuentas.IgnoreQueryFilters().AsNoTracking().SingleAsync(c => c.NombreUsuario == usuario);
        var empleado = await DbContext.Empleados.IgnoreQueryFilters().AsNoTracking().SingleAsync(e => e.Id == cuenta.EmpleadoId);
        var empresaId = cuenta.TenantId!.Value;
        UsarEmpresa(empresaId, empleado.Sucursal_Base_ID, empleado.Id);

        var sucursal = await DbContext.Sucursales.SingleAsync(s => s.Id == empleado.Sucursal_Base_ID);
        _ = sucursal.ConfigurarFacturacion(codigoEstablecimiento, formatoImpresion).IsSuccess.Should().BeTrue();
        // The sign-up already created the B001 boleta series
        foreach (var (tipo, prefijo) in new[] { (TipoComprobante.Factura, "F001"), (TipoComprobante.NotaCredito, "BC01"), (TipoComprobante.NotaCredito, "FC01") })
        {
            _ = DbContext.SUNATSeriesFiscales.Add(SunatSerieFiscal.Create(sucursal.Id, tipo, prefijo, 0, SunatSerieFiscal.EstadoActiva).Value!);
        }

        _ = await DbContext.SaveChangesAsync();
        var sesion = await new PosCatalogSeeder(DbContext).SeedSesionAbiertaAsync(sucursal.Id, empleado.Id, 500m);

        var apiKey = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        var webhookSecret = "whsec_" + Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        if (facturacion)
        {
            CurrentUser.EsAdminPlataforma = true;
            var guardada = await Sender.Send(new GuardarConfiguracionSunatCommand(empresaId, apiKey, webhookSecret, true, DateTime.UtcNow.AddMinutes(-5)));
            CurrentUser.EsAdminPlataforma = false;
            _ = guardada.IsSuccess.Should().BeTrue();
        }

        DbContext.ChangeTracker.Clear();
        var http = Factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", registro.Value!.AccessToken);
        return new EscenarioSunat(empresaId, sucursal.Id, empleado.Id, sesion.Id, usuario, apiKey, webhookSecret, http);
    }

    // The fake user decides the tenant and branch every handler sees, the token only passes the permission checks
    protected void UsarEmpresa(Guid empresaId, Guid sucursalId, Guid empleadoId)
    {
        CurrentUser.Empresa = empresaId;
        CurrentUser.Sucursal = sucursalId;
        CurrentUser.Empleado = empleadoId;
    }

    protected void UsarEmpresa(EscenarioSunat e) => UsarEmpresa(e.EmpresaId, e.SucursalId, e.EmpleadoId);

    protected async Task<Guid> ProductoAsync(EscenarioSunat e, string nombre, decimal precio, AfectacionIgv afectacion = AfectacionIgv.Gravado, decimal stock = 100m)
    {
        var laboratorio = Laboratorio.Create($"Lab{Guid.NewGuid():N}"[..20], null).Value!;
        var unidad = UnidadMedida.Create($"U{Guid.NewGuid():N}"[..10], "Unidad").Value!;
        _ = DbContext.Laboratorios.Add(laboratorio);
        _ = DbContext.UnidadesMedida.Add(unidad);
        _ = await DbContext.SaveChangesAsync();

        var medicamento = Medicamento.Create($"MED-{Guid.NewGuid():N}"[..20], nombre, laboratorio.Id, unidad.Id, CondicionVenta.VentaLibreOTC, precio, afectacion).Value!;
        _ = DbContext.Medicamentos.Add(medicamento);
        _ = await DbContext.SaveChangesAsync();

        var lote = await new PosCatalogSeeder(DbContext).SeedLoteAsync(medicamento.Id, e.SucursalId, stock);
        DbContext.ChangeTracker.Clear();
        return lote.Id;
    }

    // A cash sale through POST /api/v1/ventas, the body is what the web app sends
    protected static async Task<VentaCreadaDto> VenderAsync(EscenarioSunat e, decimal pago, object[] detalles, object? extra = null)
    {
        var cuerpo = new Dictionary<string, object?>
        {
            ["sesionId"] = e.SesionId,
            ["detalles"] = detalles,
            ["pagos"] = new[] { new { metodoPago = MetodoPago.Efectivo, montoPagado = pago, referenciaOperacion = (string?)null } }
        };
        foreach (var propiedad in extra?.GetType().GetProperties() ?? [])
        {
            cuerpo[propiedad.Name] = propiedad.GetValue(extra);
        }

        var respuesta = await e.Http.PostAsJsonAsync("/api/v1/ventas", cuerpo);
        var texto = await respuesta.Content.ReadAsStringAsync();
        _ = respuesta.IsSuccessStatusCode.Should().BeTrue(because: texto);
        return (await respuesta.Content.ReadFromJsonAsync<VentaCreadaDto>())!;
    }

    protected static object Linea(Guid loteId, decimal cantidad) => new { loteId, cantidad };

    // One cycle of the company exactly as the worker runs it: own scope, decrypted key, real processor and HTTP client
    protected async Task ProcesarColaAsync(EscenarioSunat e)
    {
        using var scope = Factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var config = await context.SUNATConfiguraciones.IgnoreQueryFilters().AsNoTracking().SingleAsync(c => c.TenantId == e.EmpresaId && c.Habilitado);
        var apiKey = scope.ServiceProvider.GetRequiredService<ISecretosSunat>().Descifrar(config.ApiKeyCifrada, e.EmpresaId, PropositoSecretoSunat.ApiKey);
        _ = apiKey.IsSuccess.Should().BeTrue();

        _ = await scope.ServiceProvider.GetRequiredService<SunatEnvioProcessor>().ProcesarAsync(config, apiKey.Value!, CancellationToken.None);
    }

    protected Task<SunatComprobanteEmitido> ComprobanteDeVentaAsync(Guid ventaId) =>
        (from c in DbContext.SUNATComprobantesEmitidos.IgnoreQueryFilters().AsNoTracking()
         join s in DbContext.SUNATSeriesFiscales.IgnoreQueryFilters() on c.SerieId equals s.Id
         where c.TransaccionId == ventaId && (s.TipoComprobante == TipoComprobante.Boleta || s.TipoComprobante == TipoComprobante.Factura)
         select c).SingleAsync();

    protected Task<SunatEnvio> EnvioAsync(Guid comprobanteId) =>
        DbContext.SUNATEnvios.IgnoreQueryFilters().AsNoTracking().SingleAsync(x => x.ComprobanteId == comprobanteId);

    protected Task<SunatEnvio?> EnvioOpcionalAsync(Guid comprobanteId) =>
        DbContext.SUNATEnvios.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(x => x.ComprobanteId == comprobanteId);

    protected Task<decimal> StockAsync(Guid loteId) =>
        DbContext.LotesEnSucursal.IgnoreQueryFilters().AsNoTracking().Where(i => i.LoteId == loteId).Select(i => i.CantidadFisica).SingleAsync();

    // A sale charged and accepted by the fake API, the usual starting point of the endpoint tests
    protected async Task<(Guid VentaId, SunatComprobanteEmitido Comprobante)> VentaAceptadaAsync(EscenarioSunat e, decimal precio = 12.5m)
    {
        var loteId = await ProductoAsync(e, "Paracetamol 500mg", precio);
        var venta = await VenderAsync(e, precio, [Linea(loteId, 1m)]);
        await ProcesarColaAsync(e);
        var comprobante = await ComprobanteDeVentaAsync(venta.VentaId);
        _ = (await EnvioAsync(comprobante.Id)).Estado.Should().Be(EstadoEnvioSunat.Aceptado);
        return (venta.VentaId, comprobante);
    }

    protected HttpClient ClienteAnonimo() => Factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });

    // Signed exactly like the billing API signs its deliveries
    protected async Task<HttpResponseMessage> WebhookAsync(EscenarioSunat e, string cuerpo, string? secreto = null, DateTimeOffset? instante = null, string? firma = null)
    {
        var bytes = Encoding.UTF8.GetBytes(cuerpo);
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/webhooks/sunat/{e.EmpresaId}") { Content = new ByteArrayContent(bytes) };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        request.Headers.Add(SunatWebhookFirma.Header, firma ?? Firmar(secreto ?? e.WebhookSecret, bytes, instante ?? DateTimeOffset.UtcNow));
        using var client = ClienteAnonimo();
        return await client.SendAsync(request);
    }

    protected static string EventoWebhook(string tipo, string? externalId, Guid? documentoId) =>
        System.Text.Json.JsonSerializer.Serialize(new { eventId = Guid.NewGuid(), type = tipo, data = new { externalId, documentId = documentoId } });

    private static string Firmar(string secreto, byte[] cuerpo, DateTimeOffset instante)
    {
        var t = instante.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        byte[] datos = [.. Encoding.UTF8.GetBytes(t + "."), .. cuerpo];
        return $"t={t},v1={Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secreto), datos))}";
    }
}
