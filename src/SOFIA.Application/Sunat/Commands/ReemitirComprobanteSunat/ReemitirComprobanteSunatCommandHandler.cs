using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Extensions;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Application.SeriesFiscales;
using SOFIA.Application.Sunat.Common;
using SOFIA.Application.Sunat.Envios;
using SOFIA.Application.Ventas.Common;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;

namespace SOFIA.Application.Sunat.Commands.ReemitirComprobanteSunat;

// A rejected number is used up, so the same operation is issued again under the next one; the worker sends it, never this request
public class ReemitirComprobanteSunatCommandHandler(IApplicationDbContext context, ICurrentUser currentUser, SunatPayloadBuilder builder)
    : IRequestHandler<ReemitirComprobanteSunatCommand, Result<ComprobanteReemitidoDto>>
{
    public async Task<Result<ComprobanteReemitidoDto>> Handle(ReemitirComprobanteSunatCommand request, CancellationToken cancellationToken)
    {
        var acceso = await SunatComprobanteAcceso.ResolverAsync(context, currentUser, request.ComprobanteId, false, cancellationToken);
        if (!acceso.IsSuccess)
        {
            return Result.Failure<ComprobanteReemitidoDto>(acceso.Error, acceso.StatusCode);
        }

        var (rechazado, sucursalId, _, envio) = acceso.Value;
        var config = await context.SUNATConfiguraciones.AsNoTracking().FirstOrDefaultAsync(c => c.Habilitado, cancellationToken);
        if (config is null)
        {
            return Result.Failure<ComprobanteReemitidoDto>(SunatErrores.FacturacionNoConfigurada, 409);
        }

        var serieRechazada = await context.SUNATSeriesFiscales.IgnoreQueryFilters([QueryFilters.SoftDelete]).AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == rechazado.SerieId, cancellationToken);
        if (serieRechazada is null || !SunatComprobanteAcceso.PuedeReemitir(rechazado, serieRechazada.TipoComprobante, envio))
        {
            return Result.Failure<ComprobanteReemitidoDto>(SunatErrores.ReemisionNoPermitida, 409);
        }

        if (await context.SUNATComprobantesEmitidos.AnyAsync(c => c.ReemplazaComprobanteId == rechazado.Id, cancellationToken))
        {
            return Result.Failure<ComprobanteReemitidoDto>(SunatErrores.YaReemitido, 409);
        }

        var tipo = serieRechazada.TipoComprobante;
        var cliente = ResolverCliente(rechazado, tipo, request.Cliente);
        if (cliente.IsFailure)
        {
            return Result.Failure<ComprobanteReemitidoDto>(cliente.Error);
        }

        var serie = await SunatComprobanteAcceso.SerieActivaAsync(context, sucursalId, tipo, serieRechazada.PrefijoSerie[0], serieRechazada.Id, cancellationToken);
        if (serie is null)
        {
            return Result.Failure<ComprobanteReemitidoDto>(SunatErrores.SerieNoActiva);
        }

        // Last step before saving: the number is taken at once and is lost if something fails later
        var numero = await context.IncrementarCorrelativoSunatAsync(serie.Id, cancellationToken);
        var nuevo = rechazado.Reemitir(serie.Id, numero, cliente.Value);
        if (nuevo.IsFailure)
        {
            return Result.Failure<ComprobanteReemitidoDto>(nuevo.Error);
        }

        _ = context.SUNATComprobantesEmitidos.Add(nuevo.Value);
        var notas = await ReenlazarDevolucionesAsync(rechazado.Id, nuevo.Value, tipo, cancellationToken);

        try
        {
            _ = await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueIndexViolation(SerieFiscalIndexes.ReemplazoUnico))
        {
            return Result.Failure<ComprobanteReemitidoDto>(SunatErrores.YaReemitido, 409);
        }

        await ReencolarNotasAsync(notas, config, cancellationToken);
        return Result.Success(new ComprobanteReemitidoDto(nuevo.Value.Id, $"{serie.PrefijoSerie}-{numero:D8}"));
    }

    private static Result<ClienteComprobanteFiscal> ResolverCliente(SunatComprobanteEmitido rechazado, TipoComprobante tipo, ClienteCorregidoDto? corregido)
    {
        if (tipo == TipoComprobante.NotaCredito)
        {
            return corregido is null
                ? Result.Success(Actual(rechazado))
                : Result.Failure<ClienteComprobanteFiscal>(SunatErrores.ClienteNoPermitido);
        }

        var cliente = corregido is null ? Actual(rechazado) : Corregido(corregido, tipo);
        var anonimo = SunatClientes.EsAnonimo(cliente.TipoDocumento, cliente.Numero);
        var valido = tipo == TipoComprobante.Factura
            ? cliente.TipoDocumento == TipoDocumentoIdentidad.Ruc && !anonimo
            : corregido is null || cliente.TipoDocumento == TipoDocumentoIdentidad.Varios || !anonimo;
        if (!valido || string.IsNullOrWhiteSpace(cliente.Nombre))
        {
            return Result.Failure<ClienteComprobanteFiscal>(SunatErrores.ClienteInvalido);
        }

        return tipo == TipoComprobante.Boleta && anonimo && SunatClientes.RequiereIdentificacion(rechazado.MontoTotalVenta)
            ? Result.Failure<ClienteComprobanteFiscal>(SunatErrores.BoletaClienteRequerido)
            : Result.Success(cliente);
    }

    private static ClienteComprobanteFiscal Actual(SunatComprobanteEmitido c) => new(c.TipoDocIdentidadCliente, c.NumeroIdentidadCliente, c.RazonSocialCliente, c.DireccionCliente);

    private static ClienteComprobanteFiscal Corregido(ClienteCorregidoDto c, TipoComprobante tipo) =>
        tipo == TipoComprobante.Boleta && c.TipoDocumento == TipoDocumentoIdentidad.Varios
            ? new(TipoDocumentoIdentidad.Varios, VentaComprobanteGenerator.NumeroClienteEventual, VentaComprobanteGenerator.NombreClienteEventual)
            : new(c.TipoDocumento, c.Numero?.Trim() ?? string.Empty, c.Nombre?.Trim() ?? string.Empty, tipo == TipoComprobante.Factura ? c.Direccion?.Trim() : null);

    // Returns keep pointing at the document in force; their notes SUNAT never saw are dated after it and returned
    private async Task<List<SunatComprobanteEmitido>> ReenlazarDevolucionesAsync(Guid rechazadoId, SunatComprobanteEmitido nuevo, TipoComprobante tipo, CancellationToken cancellationToken)
    {
        if (tipo == TipoComprobante.NotaCredito)
        {
            var devolucion = await context.Devoluciones.FirstOrDefaultAsync(d => d.ComprobanteNcId == rechazadoId, cancellationToken);
            devolucion?.CambiarNotaCredito(nuevo.Id);
            return [];
        }

        var devoluciones = await context.Devoluciones.Where(d => d.ComprobanteOrigenId == rechazadoId).ToListAsync(cancellationToken);
        devoluciones.ForEach(d => d.CambiarComprobanteOrigen(nuevo.Id));

        var notaIds = devoluciones.Where(d => d.ComprobanteNcId is not null).Select(d => d.ComprobanteNcId!.Value).ToList();
        var notas = await context.SUNATComprobantesEmitidos
            .Where(c => notaIds.Contains(c.Id) && !context.SUNATEnvios.Any(e => e.ComprobanteId == c.Id && e.DocumentoApiId != null))
            .ToListAsync(cancellationToken);
        notas.ForEach(n => n.ReprogramarEmision(nuevo.FechaEmision));
        return notas;
    }

    // Their stored request still names the rejected number, so it is rebuilt and waits in the queue for the new document
    private async Task ReencolarNotasAsync(List<SunatComprobanteEmitido> notas, SunatTenantConfig config, CancellationToken cancellationToken)
    {
        var ids = notas.ConvertAll(n => n.Id);
        var envios = await context.SUNATEnvios.Where(e => ids.Contains(e.ComprobanteId)).ToListAsync(cancellationToken);
        foreach (var envio in envios)
        {
            var borrador = await builder.ConstruirAsync(notas.Find(n => n.Id == envio.ComprobanteId)!, config.TenantId!.Value, config.DesdeUtc, cancellationToken);

            // One that still cannot be built stays failed with its code and keeps its manual retry
            if (borrador.EsValido && borrador.ExternalId == envio.ExternalId && envio.ReintentarManualmente().IsSuccess)
            {
                _ = envio.ActualizarPayload(borrador.Ruta!, borrador.PayloadJson!);
            }
        }

        if (envios.Count > 0)
        {
            _ = await context.SaveChangesAsync(cancellationToken);
        }
    }
}
