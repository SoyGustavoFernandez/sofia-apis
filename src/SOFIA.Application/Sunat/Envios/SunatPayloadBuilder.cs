using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Application.Sunat.Contracts;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;

namespace SOFIA.Application.Sunat.Envios;

// Turns a stored comprobante into the request of the billing API, it runs without tenant context so every query names the company
public sealed class SunatPayloadBuilder(IApplicationDbContext context)
{
    public const int MaximoLineas = 500;
    public const string Moneda = "PEN";
    public const string UnidadProducto = "NIU";
    public const string UnidadServicio = "ZZ";

    private sealed record Identidad(string ExternalId, string DocumentType, string Series, int Number);

    private sealed record LineaProducto(SunatLine Base, SunatLine? Presentacion);

    public async Task<SunatEnvioBorrador> ConstruirAsync(SunatComprobanteEmitido comprobante, Guid empresaId, DateTime desdeUtc, CancellationToken cancellationToken)
    {
        var serie = await PorReferencia(context.SUNATSeriesFiscales).FirstOrDefaultAsync(s => s.Id == comprobante.SerieId, cancellationToken);
        if (serie?.TipoComprobante == TipoComprobante.NotaCredito)
        {
            return await ConstruirNotaAsync(comprobante, serie, empresaId, desdeUtc, cancellationToken);
        }

        // The sale id is the externalId, so this sale can never be billed twice; a replacement needs its own because the rejected one used it
        var externalId = comprobante.ReemplazaComprobanteId is null ? comprobante.TransaccionId : comprobante.Id;
        var identidad = new Identidad(externalId.ToString(), TipoSunat(serie?.TipoComprobante) ?? "00", serie?.PrefijoSerie ?? string.Empty, comprobante.NumeroCorrelativo);
        if (serie is null)
        {
            return Fallo(identidad, "Sunat.Serie.NoEncontrada", "The series of the document does not exist.");
        }

        return serie.TipoComprobante is TipoComprobante.Boleta or TipoComprobante.Factura
            ? await ConstruirVentaAsync(comprobante, serie, identidad, empresaId, cancellationToken)
            : Fallo(identidad, "Sunat.TipoComprobante.NoSoportado", $"A {serie.TipoComprobante} is not sent to SUNAT.");
    }

    // Catalog 01 code of the types SOFIA sends, null for the rest
    public static string? TipoSunat(TipoComprobante? tipo) => tipo switch
    {
        TipoComprobante.Factura => SunatDocumentTypes.Factura,
        TipoComprobante.Boleta => SunatDocumentTypes.Boleta,
        TipoComprobante.NotaCredito => SunatDocumentTypes.NotaCredito,
        TipoComprobante.Ticket or TipoComprobante.NotaDebito or TipoComprobante.Proforma or null => null,
        _ => null
    };

    // Every line is rounded like the API does, a fiscal document must never differ from what was charged
    public static decimal Total(IEnumerable<SunatLine> lineas) => lineas.Sum(l => Math.Round(l.Quantity * l.UnitPrice, 2, MidpointRounding.AwayFromZero));

    private async Task<SunatEnvioBorrador> ConstruirVentaAsync(SunatComprobanteEmitido comprobante, SunatSerieFiscal serie, Identidad identidad, Guid empresaId, CancellationToken cancellationToken)
    {
        var venta = await DeEmpresa(context.Ventas, empresaId).FirstOrDefaultAsync(v => v.Id == comprobante.TransaccionId, cancellationToken);
        if (venta is null)
        {
            return Fallo(identidad, "Sunat.Venta.NoEncontrada", "The sale of the document does not exist in the company.");
        }

        var (lineas, error) = await LineasDeVentaAsync(venta, comprobante.MontoTotalVenta, cancellationToken);
        if (error is not null)
        {
            return Fallo(identidad, error);
        }

        var (fecha, hora) = SunatFechas.Lima(comprobante.FechaEmision);
        var request = new SunatInvoiceRequest
        {
            ExternalId = identidad.ExternalId,
            DocumentType = identidad.DocumentType,
            Series = serie.PrefijoSerie,
            Number = comprobante.NumeroCorrelativo,
            IssueDate = fecha,
            IssueTime = hora,
            Currency = Moneda,
            PricesIncludeIgv = true,
            Customer = Cliente(comprobante, serie.TipoComprobante),
            PaymentTerms = SunatPaymentTerms.Cash,
            Branch = await SucursalAsync(venta.SucursalId, cancellationToken),
            Lines = lineas
        };

        return new SunatEnvioBorrador(identidad.ExternalId, identidad.DocumentType, identidad.Series, identidad.Number, SunatRutas.Invoices, SunatJson.Serialize(request), null);
    }

    // Every product and service of the sale, shared by its boleta or factura and by the credit note that cancels it in full
    private async Task<(List<SunatLine> Lineas, Error? Error)> LineasDeVentaAsync(Venta venta, decimal esperado, CancellationToken cancellationToken)
    {
        var detalles = await Vigentes(context.DetallesVenta).Where(d => d.VentaId == venta.Id).OrderBy(d => d.Id).ToListAsync(cancellationToken);
        var servicios = await Vigentes(context.VentasServicios).Where(s => s.VentaId == venta.Id).OrderBy(s => s.Id).ToListAsync(cancellationToken);
        var productos = await ProductosPorLoteAsync(detalles.Select(d => d.LoteId), cancellationToken);

        var presentacionIds = detalles.Where(d => d.PresentacionVentaId is not null).Select(d => d.PresentacionVentaId!.Value).Distinct().ToList();
        var presentaciones = await PorReferencia(context.PresentacionesVenta).Where(p => presentacionIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, cancellationToken);

        var servicioIds = servicios.Select(s => s.ServicioId).Distinct().ToList();
        var nombresServicio = await PorReferencia(context.ServiciosCatalogo).Where(s => servicioIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.Nombre, cancellationToken);

        var lineasProducto = new List<LineaProducto>();
        foreach (var detalle in detalles)
        {
            if (!productos.TryGetValue(detalle.LoteId, out var producto))
            {
                return ([], Error.Validation("Sunat.Producto.NoEncontrado", "A sold product does not exist."));
            }

            lineasProducto.Add(LineaDeVenta(detalle, producto, presentaciones));
        }

        var lineasServicio = servicios
            .Select(s => new SunatLine(null, SunatTexto.Linea(nombresServicio.GetValueOrDefault(s.ServicioId), 500, "SERVICIO"), UnidadServicio, 1m, s.Precio, SunatTaxTypes.From(s.AfectacionIgv)))
            .ToList();

        // Presentations are billed as sold; when their stored price no longer adds up, the base unit lines are tried
        List<SunatLine> comoSeVendio = [.. lineasProducto.Select(l => l.Presentacion ?? l.Base), .. lineasServicio];
        List<SunatLine> enUnidadBase = [.. lineasProducto.Select(l => l.Base), .. lineasServicio];
        var lineas = Total(comoSeVendio) == esperado ? comoSeVendio : enUnidadBase;
        return (lineas, ValidarLineas(lineas, esperado));
    }

    private async Task<SunatEnvioBorrador> ConstruirNotaAsync(SunatComprobanteEmitido nota, SunatSerieFiscal serie, Guid empresaId, DateTime desdeUtc, CancellationToken cancellationToken)
    {
        var devolucion = nota.AnulaComprobanteId is null
            ? await DeEmpresa(context.Devoluciones, empresaId).FirstOrDefaultAsync(d => d.ComprobanteNcId == nota.Id, cancellationToken)
            : null;

        // The sale id already belongs to the boleta, each return has its own externalId and a replaced note uses its own id
        var externalId = nota.ReemplazaComprobanteId is null ? devolucion?.Id ?? nota.Id : nota.Id;
        var identidad = new Identidad(externalId.ToString(), SunatDocumentTypes.NotaCredito, serie.PrefijoSerie, nota.NumeroCorrelativo);
        var origenId = nota.AnulaComprobanteId ?? devolucion?.ComprobanteOrigenId;
        if (origenId is null)
        {
            return Fallo(identidad, "Sunat.Devolucion.NoEncontrada", "The return of the credit note does not exist in the company.");
        }

        var origen = await DeEmpresa(context.SUNATComprobantesEmitidos, empresaId).FirstOrDefaultAsync(c => c.Id == origenId, cancellationToken);
        var serieOrigen = origen is null ? null : await PorReferencia(context.SUNATSeriesFiscales).FirstOrDefaultAsync(s => s.Id == origen.SerieId, cancellationToken);
        var tipoOrigen = serieOrigen?.TipoComprobante is TipoComprobante.Boleta or TipoComprobante.Factura ? TipoSunat(serieOrigen.TipoComprobante) : null;
        if (origen is null || serieOrigen is null || tipoOrigen is null)
        {
            return Fallo(identidad, "Sunat.NotaCredito.OrigenNoEncontrado", "The credited boleta or factura does not exist.");
        }

        // A document issued before billing started never reaches the API, so its note would wait forever
        if (origen.FechaEmision < desdeUtc && !await context.SUNATEnvios.IgnoreQueryFilters([QueryFilters.Tenant, QueryFilters.SoftDelete]).AnyAsync(e => e.ComprobanteId == origen.Id, cancellationToken))
        {
            return Fallo(identidad, "Sunat.NotaCredito.OrigenNoEnviado", "The credited document was issued before electronic billing started.");
        }

        var venta = await DeEmpresa(context.Ventas, empresaId).FirstOrDefaultAsync(v => v.Id == origen.TransaccionId, cancellationToken);
        if (venta is null)
        {
            return Fallo(identidad, "Sunat.Venta.NoEncontrada", "The sale of the credited document does not exist in the company.");
        }

        var (lineas, error) = devolucion is null
            ? await LineasDeVentaAsync(venta, nota.MontoTotalVenta, cancellationToken)
            : await LineasDeDevolucionAsync(devolucion, venta.Id, nota.MontoTotalVenta, cancellationToken);
        if (error is not null)
        {
            return Fallo(identidad, error);
        }

        var (fecha, hora) = SunatFechas.Lima(nota.FechaEmision);
        var request = new SunatNoteRequest
        {
            ExternalId = identidad.ExternalId,
            Series = serie.PrefijoSerie,
            Number = nota.NumeroCorrelativo,
            IssueDate = fecha,
            IssueTime = hora,
            AffectedDocument = new SunatAffectedReference(tipoOrigen, serieOrigen.PrefijoSerie, origen.NumeroCorrelativo),
            ReasonCode = devolucion?.MotivoSunatCatalogo ?? SunatMotivosNotaCredito.AnulacionOperacion,
            Reason = devolucion is null ? SunatTexto.Linea(venta.MotivoAnulacion, 255, "ANULACION DE LA OPERACION") : SunatTexto.Linea(devolucion.SustentoDescriptivo, 255, "DEVOLUCION"),
            PricesIncludeIgv = true,
            Branch = await SucursalAsync(venta.SucursalId, cancellationToken),
            Lines = lineas
        };

        return new SunatEnvioBorrador(identidad.ExternalId, identidad.DocumentType, identidad.Series, identidad.Number, SunatRutas.CreditNotes, SunatJson.Serialize(request), null);
    }

    private async Task<(List<SunatLine> Lineas, Error? Error)> LineasDeDevolucionAsync(DevolucionCabecera devolucion, Guid ventaId, decimal esperado, CancellationToken cancellationToken)
    {
        var devueltos = await Vigentes(context.DetallesDevolucion).Where(d => d.DevolucionId == devolucion.Id).OrderBy(d => d.Id).ToListAsync(cancellationToken);
        var detalleIds = devueltos.Select(d => d.DetalleVentaId).Distinct().ToList();
        var vendidos = await Vigentes(context.DetallesVenta).Where(d => detalleIds.Contains(d.Id) && d.VentaId == ventaId).ToDictionaryAsync(d => d.Id, cancellationToken);
        var productos = await ProductosPorLoteAsync(vendidos.Values.Select(d => d.LoteId), cancellationToken);

        // Same unit price and quantity SOFIA used to compute the credited amount, with the affectation of the sold line
        var lineas = new List<SunatLine>();
        foreach (var devuelto in devueltos)
        {
            if (!vendidos.TryGetValue(devuelto.DetalleVentaId, out var vendido) || !productos.TryGetValue(vendido.LoteId, out var producto))
            {
                return ([], Error.Validation("Sunat.Producto.NoEncontrado", "A returned line does not exist."));
            }

            lineas.Add(new SunatLine(Codigo(producto), Descripcion(producto.NombreComercial), UnidadProducto, devuelto.CantidadDevuelta, vendido.PrecioFijadoUnidad, SunatTaxTypes.From(vendido.AfectacionIgv)));
        }

        return (lineas, ValidarLineas(lineas, esperado));
    }

    private static LineaProducto LineaDeVenta(DetalleVenta detalle, Medicamento producto, IReadOnlyDictionary<Guid, PresentacionVenta> presentaciones)
    {
        var tipo = SunatTaxTypes.From(detalle.AfectacionIgv);
        var codigo = Codigo(producto);
        var enBase = new SunatLine(codigo, Descripcion(producto.NombreComercial), UnidadProducto, detalle.CantidadVendida, detalle.PrecioFijadoUnidad, tipo);

        // The stored base unit price keeps 2 decimals, so a presentation is only used while its current price matches what was charged
        if (detalle.PresentacionVentaId is { } presentacionId && detalle.CantidadEnPresentacion is > 0 && presentaciones.TryGetValue(presentacionId, out var presentacion)
            && presentacion.PrecioVenta > 0
            && Math.Abs((detalle.CantidadEnPresentacion.Value * presentacion.PrecioVenta) - (detalle.CantidadVendida * detalle.PrecioFijadoUnidad)) <= detalle.CantidadVendida * 0.005m)
        {
            var comoSeVendio = new SunatLine(codigo, Descripcion($"{producto.NombreComercial} - {presentacion.Descripcion}"), UnidadProducto, detalle.CantidadEnPresentacion.Value, presentacion.PrecioVenta, tipo);
            return new LineaProducto(enBase, comoSeVendio);
        }

        return new LineaProducto(enBase, null);
    }

    private static Error? ValidarLineas(IReadOnlyList<SunatLine> lineas, decimal esperado)
    {
        if (lineas.Count == 0)
        {
            return Error.Validation("Sunat.Lineas.Vacias", "The document has no lines.");
        }

        if (lineas.Count > MaximoLineas)
        {
            return Error.Validation("Sunat.Lineas.Demasiadas", "The billing API takes up to 500 lines.");
        }

        if (lineas.Any(l => l.Quantity <= 0 || l.UnitPrice <= 0))
        {
            return Error.Validation("Sunat.Linea.PrecioInvalido", "Free or zero priced lines are not supported.");
        }

        var total = Total(lineas);
        return total == esperado ? null : Error.Validation("Sunat.Total.NoCuadra", $"Lines add up to {total} and the document to {esperado}.");
    }

    // An anonymous boleta omits the customer and the API prints "CLIENTES VARIOS"
    private static SunatCustomer? Cliente(SunatComprobanteEmitido comprobante, TipoComprobante tipo)
    {
        if (tipo == TipoComprobante.Boleta && SunatClientes.EsAnonimo(comprobante.TipoDocIdentidadCliente, comprobante.NumeroIdentidadCliente))
        {
            return null;
        }

        var direccion = SunatTexto.Linea(comprobante.DireccionCliente, SunatComprobanteEmitido.DireccionClienteMaxLength);
        return new SunatCustomer(
            comprobante.TipoDocIdentidadCliente,
            comprobante.NumeroIdentidadCliente,
            SunatTexto.Linea(comprobante.RazonSocialCliente, 200, minimo: 3),
            tipo == TipoComprobante.Factura && direccion.Length > 0 ? direccion : null);
    }

    // 0000 accepts nothing but the exact fiscal line, so the address is left out; without a code it is printed and the API warns
    private async Task<SunatBranch?> SucursalAsync(Guid sucursalId, CancellationToken cancellationToken)
    {
        var sucursal = await PorReferencia(context.Sucursales).FirstOrDefaultAsync(s => s.Id == sucursalId, cancellationToken);
        if (sucursal is null)
        {
            return null;
        }

        var direccion = SunatTexto.Linea(sucursal.Direccion_Fisica, 200);
        var codigo = sucursal.CodigoEstablecimiento;
        var omitir = codigo == "0000" || direccion.Length == 0;
        return new SunatBranch(SunatTexto.Linea(sucursal.Nombre, 100, "PRINCIPAL"), omitir ? null : direccion, codigo);
    }

    private async Task<Dictionary<Guid, Medicamento>> ProductosPorLoteAsync(IEnumerable<Guid> loteIds, CancellationToken cancellationToken)
    {
        var ids = loteIds.Distinct().ToList();
        var lotes = await PorReferencia(context.LotesInventario).Where(l => ids.Contains(l.Id)).Select(l => new { l.Id, l.ProductoId }).ToListAsync(cancellationToken);
        var productoIds = lotes.Select(l => l.ProductoId).Distinct().ToList();
        var productos = await PorReferencia(context.Medicamentos).Where(m => productoIds.Contains(m.Id)).ToDictionaryAsync(m => m.Id, cancellationToken);
        return lotes.Where(l => productos.ContainsKey(l.ProductoId)).ToDictionary(l => l.Id, l => productos[l.ProductoId]);
    }

    private static string? Codigo(Medicamento producto) => SunatTexto.Linea(producto.CodigoNacional, 30) is { Length: > 0 } codigo ? codigo : null;

    private static string Descripcion(string texto) => SunatTexto.Linea(texto, 500, "PRODUCTO");

    private static SunatEnvioBorrador Fallo(Identidad identidad, string codigo, string mensaje) => Fallo(identidad, Error.Validation(codigo, mensaje));

    private static SunatEnvioBorrador Fallo(Identidad identidad, Error error) =>
        new(identidad.ExternalId, identidad.DocumentType, identidad.Series, identidad.Number, null, null, error);

    // Top level rows carry the explicit company condition that replaces the tenant filter
    private static IQueryable<T> DeEmpresa<T>(DbSet<T> set, Guid empresaId)
        where T : BaseEntity =>
        set.IgnoreQueryFilters([QueryFilters.Tenant]).AsNoTracking().Where(e => e.TenantId == empresaId);

    // Child rows of a row already checked against the company, soft deleted ones stay hidden
    private static IQueryable<T> Vigentes<T>(DbSet<T> set)
        where T : BaseEntity =>
        set.IgnoreQueryFilters([QueryFilters.Tenant]).AsNoTracking();

    // Catalog rows referenced by the company's own documents keep their data even when deleted later
    private static IQueryable<T> PorReferencia<T>(DbSet<T> set)
        where T : BaseEntity =>
        set.IgnoreQueryFilters([QueryFilters.Tenant, QueryFilters.SoftDelete]).AsNoTracking();
}
