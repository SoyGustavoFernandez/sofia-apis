using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Sunat;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;

namespace SOFIA.Application.Ventas.Common;

public static class VentaComprobanteGenerator
{
    public const string NumeroClienteEventual = "00000000";
    public const string NombreClienteEventual = "CLIENTE EVENTUAL";

    private sealed record ClienteComprobante(string TipoDocumento, string Numero, string Nombre, string? Direccion = null);

    public static Task<Result<ComprobanteEmitidoDto>> EmitirBoletaAsync(IApplicationDbContext context, Venta venta, Guid sucursalId, CancellationToken cancellationToken) =>
        EmitirComprobanteAsync(context, venta, sucursalId, new DatosComprobanteVenta(), cancellationToken);

    // Issuer, series and customer are resolved before the correlative UPDATE, which executes immediately and is kept even when the sale fails
    public static async Task<Result<ComprobanteEmitidoDto>> EmitirComprobanteAsync(IApplicationDbContext context, Venta venta, Guid sucursalId, DatosComprobanteVenta datos, CancellationToken cancellationToken)
    {
        var emisor = await GetEmisorAsync(context, sucursalId, cancellationToken);
        if (emisor?.Ruc is null)
        {
            return Result.Failure<ComprobanteEmitidoDto>(Error.Validation("Venta.Empresa.SinRuc", "The company has no RUC, so it cannot issue receipts."));
        }

        var tipo = datos.TipoEfectivo;
        if (tipo is not (TipoComprobante.Boleta or TipoComprobante.Factura))
        {
            return Result.Failure<ComprobanteEmitidoDto>(Error.Validation("Venta.TipoComprobante.NoPermitido", "Only a boleta or a factura can be issued from a sale."));
        }

        if (tipo == TipoComprobante.Factura && datos.ClienteFactura is null)
        {
            return Result.Failure<ComprobanteEmitidoDto>(Error.Validation("Venta.ClienteFactura.Requerido", "A factura needs the buyer's RUC and business name."));
        }

        var serie = await context.SUNATSeriesFiscales
            .FirstOrDefaultAsync(s => s.SucursalId == sucursalId && s.TipoComprobante == tipo && s.EstadoSerie == SunatSerieFiscal.EstadoActiva && !s.IsDeleted, cancellationToken);

        if (serie == null)
        {
            return tipo == TipoComprobante.Factura
                ? Result.Failure<ComprobanteEmitidoDto>(Error.Validation("Venta.SerieFactura.NoConfigurada", "The branch has no active factura series."))
                : Result.Failure<ComprobanteEmitidoDto>(Error.Validation("Venta.SerieBoleta.NoConfigurada", "The branch has no active boleta series."));
        }

        var cliente = tipo == TipoComprobante.Factura
            ? ClienteDeFactura(datos.ClienteFactura!)
            : await ResolveClienteAsync(context, venta.ClienteId, cancellationToken);

        // SUNAT rejects an anonymous boleta above S/ 700, checked only for companies that send their documents
        if (tipo == TipoComprobante.Boleta && SunatClientes.RequiereIdentificacion(venta.MontoTotalBruto) && SunatClientes.EsAnonimo(cliente.TipoDocumento, cliente.Numero)
            && await context.SUNATConfiguraciones.AnyAsync(c => c.Habilitado, cancellationToken))
        {
            return Result.Failure<ComprobanteEmitidoDto>(Error.Validation("Venta.Boleta.ClienteRequerido", "A boleta above S/ 700 needs an identified customer."));
        }

        return await GenerateAsync(context, venta, serie, emisor, cliente, cancellationToken);
    }

    public static async Task<EmisorComprobante?> GetEmisorAsync(IApplicationDbContext context, Guid sucursalId, CancellationToken cancellationToken)
    {
        var emisor = await context.Sucursales
            .Where(s => s.Id == sucursalId)
            .Join(context.Empresas, s => s.EmpresaId, e => (Guid?)e.Id, (s, e) => new { e.Nombre, e.RUC, s.Direccion_Fisica })
            .FirstOrDefaultAsync(cancellationToken);

        return emisor == null ? null : new EmisorComprobante(emisor.Nombre, emisor.RUC?.Value, emisor.Direccion_Fisica);
    }

    // Line amounts with the affectation snapshot of each product and service line
    public static MontosComprobante DesglosarVenta(Venta venta) => MontosComprobante.Desglosar(
        venta.Detalles.Select(d => (d.AfectacionIgv, d.PrecioFijadoUnidad * d.CantidadVendida))
            .Concat(venta.Servicios.Select(s => (s.AfectacionIgv, s.Precio))),
        venta.MontoTotalBruto);

    private static async Task<Result<ComprobanteEmitidoDto>> GenerateAsync(IApplicationDbContext context, Venta venta, SunatSerieFiscal serie, EmisorComprobante emisor, ClienteComprobante cliente, CancellationToken cancellationToken)
    {
        var correlativo = await context.IncrementarCorrelativoSunatAsync(serie.Id, cancellationToken);

        var total = venta.MontoTotalBruto;
        var montos = DesglosarVenta(venta);

        // Created as NoEnviado: the delivery worker sends it when the company has electronic billing enabled
        var comprobanteResult = SunatComprobanteEmitido.Create(
            venta.Id, serie.Id, correlativo,
            cliente.TipoDocumento, cliente.Numero, cliente.Nombre,
            montos.Gravado, montos.Exonerado, montos.Igv, total,
            null,
            EstadoComprobanteSunat.NoEnviado,
            null,
            null,
            null,
            montoInafecto: montos.Inafecto,
            direccionCliente: cliente.Direccion,
            emisorRazonSocial: emisor.RazonSocial,
            emisorRuc: emisor.Ruc,
            emisorDireccion: emisor.Direccion);

        if (!comprobanteResult.IsSuccess)
        {
            return Result.Failure<ComprobanteEmitidoDto>(comprobanteResult.Error);
        }

        _ = context.SUNATComprobantesEmitidos.Add(comprobanteResult.Value);
        return Result.Success(new ComprobanteEmitidoDto(
            serie.TipoComprobante.ToString(),
            $"{serie.PrefijoSerie}-{correlativo:D8}",
            EstadoComprobanteSunat.NoEnviado,
            null,
            null,
            null,
            emisor.RazonSocial,
            emisor.Ruc,
            emisor.Direccion,
            cliente.TipoDocumento,
            cliente.Numero,
            cliente.Nombre,
            cliente.Direccion));
    }

    private static ClienteComprobante ClienteDeFactura(ClienteFacturaDto cliente) => new(
        TipoDocumentoIdentidad.Ruc,
        cliente.Ruc.Trim(),
        cliente.RazonSocial.Trim(),
        string.IsNullOrWhiteSpace(cliente.Direccion) ? null : cliente.Direccion.Trim());

    // Patients registered before the document type existed are billed as "varios" with their own number and name
    private static async Task<ClienteComprobante> ResolveClienteAsync(IApplicationDbContext context, Guid? clienteId, CancellationToken cancellationToken)
    {
        var paciente = clienteId is null
            ? null
            : await context.Pacientes.AsNoTracking().FirstOrDefaultAsync(p => p.Id == clienteId, cancellationToken);

        return paciente is null || paciente.DocIdentidadGub.Length > 20
            ? new(TipoDocumentoIdentidad.Varios, NumeroClienteEventual, NombreClienteEventual)
            : new(paciente.TipoDocumento ?? TipoDocumentoIdentidad.Varios, paciente.DocIdentidadGub, paciente.NombreApellidos);
    }

    // Prices include IGV: the taxable base is total / 1.18 and IGV is the remainder, so both always add up to the total
    public static (decimal Gravado, decimal Igv) DesglosarIgv(decimal total)
    {
        var gravado = Math.Round(total / 1.18m, 2, MidpointRounding.AwayFromZero);
        return (gravado, total - gravado);
    }
}
