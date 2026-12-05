using MockQueryable.Moq;
using Moq;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;

namespace SOFIA.UnitTests.Sunat;

// In-memory company with a branch, a product and its series, wired into a mocked context for the billing tests
internal sealed class SunatEscenario
{
    public Guid EmpresaId { get; } = Guid.NewGuid();
    public Mock<IApplicationDbContext> Context { get; } = new();

    public List<SunatSerieFiscal> Series { get; } = [];
    public List<Venta> Ventas { get; } = [];
    public List<DetalleVenta> Detalles { get; } = [];
    public List<VentaServicio> Servicios { get; } = [];
    public List<PresentacionVenta> Presentaciones { get; } = [];
    public List<ServicioCatalogo> Catalogo { get; } = [];
    public List<LoteInventario> Lotes { get; } = [];
    public List<Medicamento> Medicamentos { get; } = [];
    public List<Sucursal> Sucursales { get; } = [];
    public List<DevolucionCabecera> Devoluciones { get; } = [];
    public List<DevolucionDetalle> DetallesDevolucion { get; } = [];
    public List<SunatComprobanteEmitido> Comprobantes { get; } = [];
    public List<SunatEnvio> Envios { get; } = [];
    public List<SunatEnvio> EnviosAgregados { get; } = [];
    public List<SunatTenantConfig> Configuraciones { get; } = [];

    public Sucursal Sucursal { get; }
    public Medicamento Producto { get; }
    public LoteInventario Lote { get; }
    public SunatSerieFiscal SerieBoleta { get; }
    public SunatSerieFiscal SerieFactura { get; }
    public SunatSerieFiscal SerieNotaB { get; }

    public SunatEscenario()
    {
        Sucursal = Sucursal.Create("Sede Centro", "Av. Arequipa 123, Lima", "LIC-1", null, EmpresaId).Value!.ConTenant(EmpresaId);
        Sucursales.Add(Sucursal);
        Producto = Medicamento.Create("COD-001", "Paracetamol 500mg", Guid.NewGuid(), Guid.NewGuid(), CondicionVenta.VentaLibreOTC, 1m).Value!.ConTenant(EmpresaId);
        Medicamentos.Add(Producto);
        Lote = LoteInventario.Create(Producto.Id, "L-1", null, DateTimeOffset.UtcNow.AddYears(1)).Value!.ConTenant(EmpresaId);
        Lotes.Add(Lote);
        SerieBoleta = Serie(TipoComprobante.Boleta, "B001");
        SerieFactura = Serie(TipoComprobante.Factura, "F001");
        SerieNotaB = Serie(TipoComprobante.NotaCredito, "BC01");
    }

    public SunatSerieFiscal Serie(TipoComprobante tipo, string prefijo)
    {
        var serie = SunatSerieFiscal.Create(Sucursal.Id, tipo, prefijo, 0, SunatSerieFiscal.EstadoActiva).Value!.ConTenant(EmpresaId);
        Series.Add(serie);
        return serie;
    }

    public DetalleVenta Linea(decimal cantidad, decimal precio, AfectacionIgv afectacion = AfectacionIgv.Gravado, Guid? presentacionId = null, decimal? cantidadPresentacion = null) =>
        DetalleVenta.Create(Lote.Id, cantidad, precio, 0.5m, null, presentacionId, cantidadPresentacion, afectacion).Value!.ConTenant(EmpresaId);

    public Venta Venta(IEnumerable<DetalleVenta> detalles, IEnumerable<VentaServicio>? servicios = null)
    {
        var venta = Domain.Entities.Venta.Create(Sucursal.Id, Guid.NewGuid(), null, Guid.NewGuid(), [.. detalles], servicios: servicios?.ToList()).Value!.ConTenant(EmpresaId);
        Ventas.Add(venta);
        Detalles.AddRange(venta.Detalles);
        Servicios.AddRange(venta.Servicios);
        return venta;
    }

    public SunatComprobanteEmitido Comprobante(
        Venta venta, SunatSerieFiscal serie, decimal total, string tipoDoc = "-", string numeroDoc = "00000000", string nombre = "CLIENTE VARIOS", string? direccion = null, DateTime? fecha = null, int numero = 7)
    {
        var comprobante = SunatComprobanteEmitido.Create(
            venta.Id, serie.Id, numero, tipoDoc, numeroDoc, nombre, 0, 0, 0, total, null, EstadoComprobanteSunat.NoEnviado, null, null, null,
            fecha ?? DateTime.UtcNow, 0, direccion).Value!.ConTenant(EmpresaId);
        Comprobantes.Add(comprobante);
        return comprobante;
    }

    public SunatTenantConfig Configuracion(bool habilitado = true, DateTime? desde = null)
    {
        var config = SunatTenantConfig.Create(EmpresaId, "v1.cifrado", null, habilitado, desde ?? DateTime.UtcNow.AddDays(-30)).Value!;
        Configuraciones.Add(config);
        return config;
    }

    public IApplicationDbContext Build()
    {
        _ = Context.Setup(c => c.SUNATSeriesFiscales).Returns(Series.BuildMockDbSet().Object);
        _ = Context.Setup(c => c.Ventas).Returns(Ventas.BuildMockDbSet().Object);
        _ = Context.Setup(c => c.DetallesVenta).Returns(Detalles.BuildMockDbSet().Object);
        _ = Context.Setup(c => c.VentasServicios).Returns(Servicios.BuildMockDbSet().Object);
        _ = Context.Setup(c => c.PresentacionesVenta).Returns(Presentaciones.BuildMockDbSet().Object);
        _ = Context.Setup(c => c.ServiciosCatalogo).Returns(Catalogo.BuildMockDbSet().Object);
        _ = Context.Setup(c => c.LotesInventario).Returns(Lotes.BuildMockDbSet().Object);
        _ = Context.Setup(c => c.Medicamentos).Returns(Medicamentos.BuildMockDbSet().Object);
        _ = Context.Setup(c => c.Sucursales).Returns(Sucursales.BuildMockDbSet().Object);
        _ = Context.Setup(c => c.Devoluciones).Returns(Devoluciones.BuildMockDbSet().Object);
        _ = Context.Setup(c => c.DetallesDevolucion).Returns(DetallesDevolucion.BuildMockDbSet().Object);
        _ = Context.Setup(c => c.SUNATComprobantesEmitidos).Returns(Comprobantes.BuildMockDbSet().Object);
        _ = Context.Setup(c => c.SUNATConfiguraciones).Returns(Configuraciones.BuildMockDbSet().Object);
        var envios = Envios.BuildMockDbSet();
        _ = envios.Setup(e => e.Add(It.IsAny<SunatEnvio>())).Callback<SunatEnvio>(e =>
        {
            EnviosAgregados.Add(e);
            Envios.Add(e);
        });
        _ = Context.Setup(c => c.SUNATEnvios).Returns(envios.Object);
        _ = Context.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        return Context.Object;
    }
}
