using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Extensions;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Application.Sunat.Contracts;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;

namespace SOFIA.Application.Sunat.Common;

public static class SunatComprobanteAcceso
{
    public static async Task<Result<SunatComprobanteAccesible>> ResolverAsync(
        IApplicationDbContext context, ICurrentUser currentUser, Guid comprobanteId, bool rastrear, CancellationToken cancellationToken)
    {
        var sucursal = currentUser.GetSucursalId();
        if (sucursal.IsFailure)
        {
            return Result.Failure<SunatComprobanteAccesible>(sucursal.Error, 403);
        }

        var comprobante = await context.SUNATComprobantesEmitidos.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == comprobanteId && !c.IsDeleted, cancellationToken);
        if (comprobante is null)
        {
            return Result.Failure<SunatComprobanteAccesible>(SunatErrores.ComprobanteNoEncontrado, 404);
        }

        // Credit notes point at the sale too, so one rule covers every type
        var sucursalVenta = await context.Ventas.AsNoTracking()
            .Where(v => v.Id == comprobante.TransaccionId)
            .Select(v => (Guid?)v.SucursalId)
            .FirstOrDefaultAsync(cancellationToken);
        if (sucursalVenta is null)
        {
            return Result.Failure<SunatComprobanteAccesible>(SunatErrores.ComprobanteNoEncontrado, 404);
        }

        if (sucursalVenta != sucursal.Value)
        {
            return Result.Failure<SunatComprobanteAccesible>(SunatErrores.ComprobanteOtraSucursal, 403);
        }

        var envios = rastrear ? context.SUNATEnvios : context.SUNATEnvios.AsNoTracking();
        var envio = await envios.FirstOrDefaultAsync(e => e.ComprobanteId == comprobante.Id, cancellationToken);
        var formato = await FormatoDeSucursalAsync(context, sucursalVenta.Value, cancellationToken);
        return Result.Success(new SunatComprobanteAccesible(comprobante, sucursalVenta.Value, formato, envio));
    }

    // A soft-deleted branch still prints its old comprobantes
    public static async Task<string> FormatoDeSucursalAsync(IApplicationDbContext context, Guid sucursalId, CancellationToken cancellationToken) =>
        await context.Sucursales.IgnoreQueryFilters([QueryFilters.SoftDelete]).AsNoTracking()
            .Where(s => s.Id == sucursalId)
            .Select(s => s.FormatoImpresion)
            .FirstOrDefaultAsync(cancellationToken) ?? FormatoImpresion.Ticket80;

    public static async Task<bool> FacturacionHabilitadaAsync(IApplicationDbContext context, ISunatBillingClient client, CancellationToken cancellationToken) =>
        client.Habilitado && await context.SUNATConfiguraciones.AnyAsync(c => c.Habilitado, cancellationToken);

    public static SunatEstadoComprobanteDto ToDto(
        SunatComprobanteEmitido comprobante, SunatSerieFiscal? serie, SunatEnvio? envio, string formatoImpresion, bool facturacionHabilitada, bool reemplazado)
    {
        var prefijo = serie?.PrefijoSerie ?? envio?.Series ?? string.Empty;
        return new SunatEstadoComprobanteDto(
            comprobante.Id,
            serie?.TipoComprobante,
            prefijo,
            comprobante.NumeroCorrelativo,
            envio?.FullNumber ?? $"{prefijo}-{comprobante.NumeroCorrelativo}",
            comprobante.EstadoAceptacion,
            envio?.Estado,
            envio?.EsBaja ?? false,
            envio?.UltimoCodigo,
            envio?.SunatCode,
            envio?.SunatMessage,
            LeerAdvertencias(envio?.WarningsJson),
            envio?.DigestValue ?? comprobante.HashFirmaDigital,
            envio?.IntentosTotales ?? 0,
            envio is { EstaEnCola: true } ? envio.ProximoIntentoUtc : null,
            envio?.SentAtUtc,
            envio?.AcceptedAtUtc,
            envio?.Estado is EstadoEnvioSunat.Fallido or EstadoEnvioSunat.Pendiente,
            envio?.DocumentoApiId is not null,
            !reemplazado && PuedeReemitir(comprobante, serie?.TipoComprobante, envio),
            envio?.RequiereNotaDeAnulacion ?? false,
            reemplazado,
            comprobante.TipoDocIdentidadCliente,
            comprobante.NumeroIdentidadCliente,
            comprobante.RazonSocialCliente,
            comprobante.DireccionCliente,
            formatoImpresion,
            facturacionHabilitada);
    }

    // A voided sale needs no boleta or factura, while the credit note that cancels one is still due
    public static bool PuedeReemitir(SunatComprobanteEmitido comprobante, TipoComprobante? tipo, SunatEnvio? envio) =>
        envio?.Estado == EstadoEnvioSunat.Rechazado
        && (tipo == TipoComprobante.NotaCredito
            || (tipo is TipoComprobante.Boleta or TipoComprobante.Factura && comprobante.EstadoAceptacion != EstadoComprobanteSunat.Anulado));

    // Active series of the same type, branch and letter; the one of the document wins while it is active
    public static async Task<SunatSerieFiscal?> SerieActivaAsync(
        IApplicationDbContext context, Guid sucursalId, TipoComprobante tipo, char letra, Guid? preferida, CancellationToken cancellationToken)
    {
        var activas = await context.SUNATSeriesFiscales.AsNoTracking()
            .Where(s => s.SucursalId == sucursalId && s.TipoComprobante == tipo && s.EstadoSerie == SunatSerieFiscal.EstadoActiva && !s.IsDeleted)
            .ToListAsync(cancellationToken);
        return activas.Find(s => s.Id == preferida) ?? activas.Find(s => s.PrefijoSerie[0] == letra);
    }

    // A malformed stored value shows no warnings instead of breaking the status screen
    public static IReadOnlyList<SunatAdvertenciaDto> LeerAdvertencias(string? warningsJson)
    {
        if (string.IsNullOrWhiteSpace(warningsJson))
        {
            return [];
        }

        try
        {
            var avisos = JsonSerializer.Deserialize<List<SunatMessage>>(warningsJson, SunatJson.Options) ?? [];
            return [.. avisos.Where(a => a is not null).Select(a => new SunatAdvertenciaDto(a.Code ?? string.Empty, a.Message ?? string.Empty))];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
