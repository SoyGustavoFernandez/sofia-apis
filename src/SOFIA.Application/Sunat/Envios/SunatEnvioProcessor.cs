using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Application.Sunat.Contracts;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;

namespace SOFIA.Application.Sunat.Envios;

// Queue of one company: enqueue new comprobantes, send, poll and void; one failing document never stops the rest
public sealed class SunatEnvioProcessor(
    IApplicationDbContext context,
    SunatPayloadBuilder builder,
    ISunatBillingClient client,
    ILogger<SunatEnvioProcessor> logger)
{
    public const int LoteMaximo = 20;
    public const string BajaSolicitada = "Sunat.Baja.Solicitada";
    public const string BajaRechazada = "Sunat.Baja.Rechazada";
    public const string RutaNoConstruida = "-";
    public const string PayloadNoConstruido = "{}";

    private static readonly TimeSpan EsperaTrasBaja = TimeSpan.FromSeconds(30);

    private static readonly TipoComprobante[] TiposEnviables = [TipoComprobante.Boleta, TipoComprobante.Factura, TipoComprobante.NotaCredito];

    // False when the billing API refused the company's credentials, so the caller stops and backs off
    public async Task<bool> ProcesarAsync(SunatTenantConfig config, string apiKey, CancellationToken cancellationToken)
    {
        var empresaId = config.TenantId!.Value;
        await EncolarAsync(empresaId, config.DesdeUtc, cancellationToken);
        await EncolarBajasAsync(empresaId, cancellationToken);

        var ahora = DateTime.UtcNow;
        var pendientes = await Envios(empresaId).AsNoTracking()
            .Where(e => e.ProximoIntentoUtc <= ahora
                && (e.Estado == EstadoEnvioSunat.Pendiente || e.Estado == EstadoEnvioSunat.EnProceso || e.Estado == EstadoEnvioSunat.BajaEnCurso))
            .OrderBy(e => e.ProximoIntentoUtc)
            .Select(e => e.Id)
            .Take(LoteMaximo)
            .ToListAsync(cancellationToken);

        foreach (var envioId in pendientes)
        {
            if (!await ProcesarEnvioAsync(empresaId, envioId, config.DesdeUtc, apiKey, cancellationToken))
            {
                return false;
            }
        }

        return true;
    }

    // The value says whether the credentials were accepted
    private async Task<bool> ProcesarEnvioAsync(Guid empresaId, Guid envioId, DateTime desdeUtc, string apiKey, CancellationToken cancellationToken)
    {
        var credencialesValidas = true;
        try
        {
            var envio = await Envios(empresaId).FirstOrDefaultAsync(e => e.Id == envioId, cancellationToken);
            var comprobante = envio is null ? null : await Comprobantes(empresaId).FirstOrDefaultAsync(c => c.Id == envio.ComprobanteId, cancellationToken);

            // A manual retry or a webhook may have moved it since the queue was read
            if (envio is null || comprobante is null || !envio.EstaEnCola || envio.ProximoIntentoUtc > DateTime.UtcNow)
            {
                return true;
            }

            if (envio.Estado == EstadoEnvioSunat.BajaEnCurso)
            {
                credencialesValidas = await DarDeBajaAsync(envio, comprobante, apiKey, cancellationToken);
            }
            else
            {
                var respuesta = envio.RequiereEmision
                    ? await client.EmitirAsync(envio.Ruta, envio.PayloadJson, apiKey, cancellationToken)
                    : await client.ConsultarAsync(envio.DocumentoApiId!.Value, apiKey, cancellationToken);
                credencialesValidas = respuesta.EsperaDocumentoAfectado && !await OrigenPuedeAceptarseAsync(empresaId, comprobante.Id, desdeUtc, cancellationToken)
                    ? DescartarNota(envio, comprobante, respuesta.Result.Error.Code)
                    : Aplicar(envio, comprobante, respuesta);
            }

            _ = await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // The sale was voided or the delivery changed meanwhile: the next cycle reads it again and repeats the same request
            logger.LogInformation("SUNAT delivery {EnvioId} changed while it was processed, it is retried later", envioId);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "SUNAT delivery {EnvioId} failed", envioId);
        }
        finally
        {
            context.DescartarCambios();
        }

        return credencialesValidas;
    }

    // The comprobante table is the outbox: it already covers sales and returns, other types are never picked
    private async Task EncolarAsync(Guid empresaId, DateTime desdeUtc, CancellationToken cancellationToken)
    {
        var envios = context.SUNATEnvios.IgnoreQueryFilters([QueryFilters.Tenant, QueryFilters.SoftDelete]);
        var series = context.SUNATSeriesFiscales.IgnoreQueryFilters([QueryFilters.Tenant, QueryFilters.SoftDelete])
            .Where(s => TiposEnviables.Contains(s.TipoComprobante))
            .Select(s => s.Id);

        var nuevos = await Comprobantes(empresaId).AsNoTracking()
            .Where(c => c.FechaEmision >= desdeUtc
                && c.EstadoAceptacion != EstadoComprobanteSunat.Aceptado
                && c.EstadoAceptacion != EstadoComprobanteSunat.Rechazado
                && series.Contains(c.SerieId)
                && !envios.Any(e => e.ComprobanteId == c.Id))
            .OrderBy(c => c.FechaEmision)
            .Take(LoteMaximo)
            .ToListAsync(cancellationToken);

        foreach (var comprobante in nuevos)
        {
            try
            {
                var envio = await CrearEnvioAsync(comprobante, empresaId, desdeUtc, cancellationToken);
                if (envio is not null)
                {
                    _ = context.SUNATEnvios.Add(envio);
                    _ = await context.SaveChangesAsync(cancellationToken);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Comprobante {ComprobanteId} could not be queued for SUNAT", comprobante.Id);
            }
            finally
            {
                context.DescartarCambios();
            }
        }
    }

    // A document that cannot be mapped is stored as failed, so it is visible and never rebuilt on every cycle
    private async Task<SunatEnvio?> CrearEnvioAsync(SunatComprobanteEmitido comprobante, Guid empresaId, DateTime desdeUtc, CancellationToken cancellationToken)
    {
        var borrador = await builder.ConstruirAsync(comprobante, empresaId, desdeUtc, cancellationToken);
        if (borrador.EsValido)
        {
            var creado = SunatEnvio.Create(empresaId, comprobante.Id, borrador.ExternalId, borrador.Ruta!, borrador.PayloadJson!, borrador.DocumentType, borrador.Series, borrador.Number);
            if (creado.IsSuccess)
            {
                return creado.Value;
            }

            borrador = borrador with { Error = creado.Error };
        }

        var fallido = SunatEnvio.Create(
            empresaId, comprobante.Id, borrador.ExternalId, RutaNoConstruida, PayloadNoConstruido,
            Ajustar(borrador.DocumentType, SunatEnvio.DocumentTypeLength, '0'), Ajustar(borrador.Series, SunatEnvio.SeriesLength, '-'), Math.Max(1, borrador.Number));
        if (!fallido.IsSuccess)
        {
            logger.LogError("Comprobante {ComprobanteId} cannot be mapped nor recorded: {Code}", comprobante.Id, fallido.Error.Code);
            return null;
        }

        _ = fallido.Value.Registrar(EstadoEnvioSunat.Fallido, null, borrador.Error?.Code);
        logger.LogError("Comprobante {ComprobanteId} cannot be mapped: {Code}", comprobante.Id, borrador.Error?.Code);
        return fallido.Value;
    }

    // AnularVenta only marks the comprobante, the accepted ones must also be voided in SUNAT
    private async Task EncolarBajasAsync(Guid empresaId, CancellationToken cancellationToken)
    {
        // One already cancelled with a credit note stays accepted in SUNAT
        var notas = Comprobantes(empresaId).Where(n => n.AnulaComprobanteId != null).Select(n => n.AnulaComprobanteId!.Value);
        var anulados = Comprobantes(empresaId).Where(c => c.EstadoAceptacion == EstadoComprobanteSunat.Anulado && !notas.Contains(c.Id)).Select(c => c.Id);
        var aceptados = await Envios(empresaId).AsNoTracking()
            .Where(e => (e.Estado == EstadoEnvioSunat.Aceptado || e.Estado == EstadoEnvioSunat.Observado) && anulados.Contains(e.ComprobanteId))
            .Select(e => e.Id)
            .Take(LoteMaximo)
            .ToListAsync(cancellationToken);

        foreach (var envioId in aceptados)
        {
            try
            {
                var envio = await Envios(empresaId).FirstOrDefaultAsync(e => e.Id == envioId, cancellationToken);
                if (envio is not null && envio.SolicitarBaja().IsSuccess)
                {
                    _ = await context.SaveChangesAsync(cancellationToken);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                logger.LogError(ex, "SUNAT delivery {EnvioId} could not start its void", envioId);
            }
            finally
            {
                context.DescartarCambios();
            }
        }
    }

    private async Task<bool> DarDeBajaAsync(SunatEnvio envio, SunatComprobanteEmitido comprobante, string apiKey, CancellationToken cancellationToken)
    {
        if (envio.DocumentoApiId is not { } documentoId)
        {
            _ = envio.Registrar(EstadoEnvioSunat.Fallido, null, "Sunat.Baja.SinDocumento");
            return true;
        }

        var solicitada = envio.UltimoCodigo == BajaSolicitada;
        var actual = await client.ConsultarAsync(documentoId, apiKey, cancellationToken);
        if (!actual.IsSuccess)
        {
            _ = envio.Reintentar(solicitada ? BajaSolicitada : actual.Result.Error.Code, actual.RetryAfter);
            return !EsCredencialRechazada(actual.Status);
        }

        var documento = actual.Value!;
        switch (documento.Status)
        {
            case SunatDocumentStatus.Voided:
                _ = envio.Registrar(EstadoEnvioSunat.DadoDeBaja, null, documento.Sunat?.ResponseCode);
                envio.RegistrarDetalleSunat(documento.FullNumber, documento.DigestValue, documento.Sunat?.ResponseCode, documento.Sunat?.Description, null);
                return true;

            case SunatDocumentStatus.Accepted when solicitada:
                // Accepted again after a request means SUNAT rejected the void, asking again would loop
                _ = envio.Registrar(EstadoEnvioSunat.Fallido, null, BajaRechazada);
                logger.LogError("SUNAT rejected the void of comprobante {ComprobanteId}", comprobante.Id);
                return true;

            case SunatDocumentStatus.Accepted:
                return await SolicitarBajaAsync(envio, comprobante, documentoId, apiKey, cancellationToken);

            case SunatDocumentStatus.Voiding or SunatDocumentStatus.Pending or SunatDocumentStatus.Sending:
                _ = envio.Reintentar(solicitada ? BajaSolicitada : documento.Status);
                return true;

            default:
                _ = envio.Registrar(EstadoEnvioSunat.Fallido, null, $"Sunat.Baja.EstadoInesperado.{documento.Status}");
                return true;
        }
    }

    private async Task<bool> SolicitarBajaAsync(SunatEnvio envio, SunatComprobanteEmitido comprobante, Guid documentoId, string apiKey, CancellationToken cancellationToken)
    {
        var motivo = await context.Ventas.IgnoreQueryFilters([QueryFilters.Tenant]).AsNoTracking()
            .Where(v => v.Id == comprobante.TransaccionId && v.TenantId == envio.TenantId)
            .Select(v => v.MotivoAnulacion)
            .FirstOrDefaultAsync(cancellationToken);

        // The sale id makes the void idempotent too
        var baja = new SunatVoidRequest(
            $"baja-{comprobante.TransaccionId}",
            [new SunatVoidItem(documentoId, SunatTexto.Linea(motivo, 100, "ANULACION DE LA OPERACION", 3))]);

        var respuesta = await client.AnularAsync(baja, apiKey, cancellationToken);
        if (respuesta.IsSuccess)
        {
            var rechazada = respuesta.Value!.Batches?.Any(b => b.Status is SunatVoidStatus.Rejected or SunatVoidStatus.NeedsReview or SunatVoidStatus.Error) ?? false;
            _ = rechazada
                ? envio.Registrar(EstadoEnvioSunat.Fallido, null, BajaRechazada)
                : envio.Reintentar(BajaSolicitada, EsperaTrasBaja);
            return true;
        }

        if (respuesta.IsTransient)
        {
            _ = envio.Reintentar(respuesta.Result.Error.Code, respuesta.RetryAfter);
            return !EsCredencialRechazada(respuesta.Status);
        }

        // Void.Document.DeadlineExceeded ends here: a person issues the credit note with reason 01 (EmitirNotaAnulacionSunat)
        _ = envio.Registrar(EstadoEnvioSunat.Fallido, null, respuesta.Result.Error.Code);
        logger.LogError("The void of comprobante {ComprobanteId} failed with {Status} {Code}", comprobante.Id, respuesta.Status, respuesta.Result.Error.Code);
        return true;
    }

    // False when the note's boleta or factura was rejected, voided, failed before reaching the API or will never be queued
    private async Task<bool> OrigenPuedeAceptarseAsync(Guid empresaId, Guid notaId, DateTime desdeUtc, CancellationToken cancellationToken)
    {
        var origenId = await context.Devoluciones.IgnoreQueryFilters([QueryFilters.Tenant]).AsNoTracking()
            .Where(d => d.TenantId == empresaId && d.ComprobanteNcId == notaId)
            .Select(d => (Guid?)d.ComprobanteOrigenId)
            .FirstOrDefaultAsync(cancellationToken)
            ?? await Comprobantes(empresaId).AsNoTracking().Where(c => c.Id == notaId).Select(c => c.AnulaComprobanteId).FirstOrDefaultAsync(cancellationToken);
        if (origenId is null)
        {
            return false;
        }

        var envioOrigen = await Envios(empresaId).AsNoTracking()
            .Where(e => e.ComprobanteId == origenId)
            .Select(e => new { e.Estado, e.DocumentoApiId })
            .FirstOrDefaultAsync(cancellationToken);
        if (envioOrigen is not null)
        {
            return envioOrigen.Estado is not (EstadoEnvioSunat.Rechazado or EstadoEnvioSunat.DadoDeBaja)
                && (envioOrigen.Estado != EstadoEnvioSunat.Fallido || envioOrigen.DocumentoApiId is not null);
        }

        // Without a delivery it can only be accepted if the queue will still pick it, with the same rule EncolarAsync uses
        return await Comprobantes(empresaId).AsNoTracking()
            .AnyAsync(c => c.Id == origenId
                && c.FechaEmision >= desdeUtc
                && c.EstadoAceptacion != EstadoComprobanteSunat.Aceptado
                && c.EstadoAceptacion != EstadoComprobanteSunat.Rechazado, cancellationToken);
    }

    // The note is never sent, it ends failed with the API code so a person can retry it once the boleta or factura is accepted
    private bool DescartarNota(SunatEnvio envio, SunatComprobanteEmitido comprobante, string codigo)
    {
        _ = envio.Registrar(EstadoEnvioSunat.Fallido, null, codigo);
        logger.LogError("Credit note {ComprobanteId} failed with {Code}: its boleta or factura will not be accepted", comprobante.Id, codigo);
        return true;
    }

    // Issue and query answers share the document body: only "status" tells what happened
    private bool Aplicar(SunatEnvio envio, SunatComprobanteEmitido comprobante, SunatApiResponse<SunatDocumentResponse> respuesta)
    {
        if (!respuesta.IsSuccess)
        {
            if (respuesta.IsTransient)
            {
                _ = envio.Reintentar(respuesta.Result.Error.Code, respuesta.RetryAfter);
                return !EsCredencialRechazada(respuesta.Status);
            }

            // Tax validation errors never succeed by repeating, a person must fix and retry
            _ = envio.Registrar(EstadoEnvioSunat.Fallido, null, respuesta.Result.Error.Code);
            logger.LogError(
                "Comprobante {ComprobanteId} failed with {Status} {Code} {Fields}",
                comprobante.Id, respuesta.Status, respuesta.Result.Error.Code, string.Join(", ", respuesta.ValidationErrors));
            return true;
        }

        var documento = respuesta.Value!;
        var observado = documento.Sunat?.Notes is { Count: > 0 };
        var (estado, estadoSofia) = documento.Status switch
        {
            SunatDocumentStatus.Accepted => (observado ? EstadoEnvioSunat.Observado : EstadoEnvioSunat.Aceptado, EstadoComprobanteSunat.Aceptado),
            SunatDocumentStatus.Rejected => (EstadoEnvioSunat.Rechazado, EstadoComprobanteSunat.Rechazado),
            SunatDocumentStatus.Voided => (EstadoEnvioSunat.DadoDeBaja, EstadoComprobanteSunat.Anulado),

            // The API requeues credential errors by itself once the SOL password is fixed, so keep polling
            SunatDocumentStatus.Error when documento.Error?.Code == "Sunat.Credentials.Invalid" => (EstadoEnvioSunat.EnProceso, EstadoComprobanteSunat.NoEnviado),
            SunatDocumentStatus.Error or SunatDocumentStatus.NeedsReview => (EstadoEnvioSunat.Fallido, EstadoComprobanteSunat.NoEnviado),
            _ => (EstadoEnvioSunat.EnProceso, EstadoComprobanteSunat.NoEnviado)
        };

        var registro = envio.Registrar(estado, documento.Id, documento.Error?.Code ?? documento.Sunat?.ResponseCode ?? documento.Status);
        if (registro.IsFailure)
        {
            logger.LogError("SUNAT delivery {EnvioId} cannot move to {Estado}", envio.Id, estado);
            return true;
        }

        envio.RegistrarDetalleSunat(documento.FullNumber, documento.DigestValue, documento.Sunat?.ResponseCode, documento.Sunat?.Description, Advertencias(documento));

        if (documento.Totals is { } totales)
        {
            var copia = comprobante.RegistrarRespuestaSunat(
                documento.DigestValue, estadoSofia, documento.Links?.Xml, documento.Links?.Cdr,
                totales.TaxableAmount, totales.ExemptAmount, totales.UnaffectedAmount, totales.IgvAmount);
            if (copia.IsFailure)
            {
                logger.LogWarning("Comprobante {ComprobanteId} kept its amounts: {Code}", comprobante.Id, copia.Error.Code);
            }
        }

        foreach (var aviso in documento.Warnings ?? [])
        {
            logger.LogWarning("Comprobante {ComprobanteId} answered with {Code}", comprobante.Id, aviso.Code);
        }

        return true;
    }

    // API warnings and SUNAT notes in one list, null when there is nothing so a stored value is kept
    public static string? Advertencias(SunatDocumentResponse documento)
    {
        List<SunatMessage> avisos =
        [
            .. documento.Warnings ?? [],
            .. (documento.Sunat?.Notes ?? []).Select(nota => new SunatMessage("Sunat.Nota", nota))
        ];
        return avisos.Count == 0 ? null : SunatJson.Serialize(avisos);
    }

    private static bool EsCredencialRechazada(int status) => status is 401 or 403;

    private static string Ajustar(string? valor, int largo, char relleno)
    {
        var texto = valor ?? string.Empty;
        return texto.Length >= largo ? texto[..largo] : texto.PadRight(largo, relleno);
    }

    // Tracked on purpose, the processor updates these rows
    private IQueryable<SunatEnvio> Envios(Guid empresaId) =>
        context.SUNATEnvios.IgnoreQueryFilters([QueryFilters.Tenant]).Where(e => e.TenantId == empresaId);

    private IQueryable<SunatComprobanteEmitido> Comprobantes(Guid empresaId) =>
        context.SUNATComprobantesEmitidos.IgnoreQueryFilters([QueryFilters.Tenant]).Where(c => c.TenantId == empresaId);
}
