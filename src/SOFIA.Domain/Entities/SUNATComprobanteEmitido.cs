using SOFIA.Domain.Common;
using SOFIA.Domain.Enums;

namespace SOFIA.Domain.Entities;

public sealed class SunatComprobanteEmitido : BaseEntity
{
    public const int DireccionClienteMaxLength = 200;
    public const int EmisorRazonSocialMaxLength = 200;
    public const int EmisorRucMaxLength = 11;
    public const int EmisorDireccionMaxLength = 255;

    private SunatComprobanteEmitido() { }

    public Guid TransaccionId { get; private set; }
    public Guid SerieId { get; private set; }
    public int NumeroCorrelativo { get; private set; }
    public DateTime FechaEmision { get; private set; }
    public string TipoDocIdentidadCliente { get; private set; } = string.Empty;
    public string NumeroIdentidadCliente { get; private set; } = string.Empty;
    public string RazonSocialCliente { get; private set; } = string.Empty;

    // Only invoices carry it, it is printed and sent to the billing API
    public string? DireccionCliente { get; private set; }

    // Issuer as it was when the document was issued, so later changes to the company or branch do not rewrite it
    public string? EmisorRazonSocial { get; private set; }
    public string? EmisorRuc { get; private set; }
    public string? EmisorDireccion { get; private set; }
    public decimal MontoGravadoIgv { get; private set; }
    public decimal MontoExonerado { get; private set; }
    public decimal MontoInafecto { get; private set; }
    public decimal MontoTotalIgv { get; private set; }
    public decimal MontoTotalVenta { get; private set; }
    public string? HashFirmaDigital { get; private set; }
    public string EstadoAceptacion { get; private set; } = string.Empty;
    public string? RutaArchivoXml { get; private set; }
    public string? RutaArchivoCdr { get; private set; }
    public string? UrlPublicaVerificacion { get; private set; }

    // Document rejected by SUNAT that this one corrects with a new number
    public Guid? ReemplazaComprobanteId { get; private set; }

    // Document this credit note cancels in full because SUNAT no longer took its void
    public Guid? AnulaComprobanteId { get; private set; }

    // Navigation Properties
    public Venta? Transaccion { get; }
    public SunatSerieFiscal? Serie { get; }

    public static Result<SunatComprobanteEmitido> Create(
        Guid transaccionId,
        Guid serieId,
        int numeroCorrelativo,
        string tipoDocIdentidadCliente,
        string numeroIdentidadCliente,
        string razonSocialCliente,
        decimal montoGravadoIgv,
        decimal montoExonerado,
        decimal montoTotalIgv,
        decimal montoTotalVenta,
        string? hashFirmaDigital,
        string estadoAceptacion,
        string? rutaArchivoXml,
        string? rutaArchivoCdr,
        string? urlPublicaVerificacion,
        DateTime? fechaEmision = null,
        decimal montoInafecto = 0,
        string? direccionCliente = null,
        string? emisorRazonSocial = null,
        string? emisorRuc = null,
        string? emisorDireccion = null)
    {
        var idError = ValidateIds(transaccionId, serieId, numeroCorrelativo);
        if (idError is not null)
        {
            return idError;
        }

        var clientError = ValidateClientData(tipoDocIdentidadCliente, numeroIdentidadCliente, razonSocialCliente);
        if (clientError is not null)
        {
            return clientError;
        }

        if (direccionCliente is { Length: > DireccionClienteMaxLength })
        {
            return Result.Failure<SunatComprobanteEmitido>(Error.Validation("SunatComprobanteEmitido.DireccionCliente", "Direccion Cliente must not exceed 200 characters."));
        }

        if (emisorRazonSocial?.Length > EmisorRazonSocialMaxLength || emisorRuc?.Length > EmisorRucMaxLength || emisorDireccion?.Length > EmisorDireccionMaxLength)
        {
            return Result.Failure<SunatComprobanteEmitido>(Error.Validation("SunatComprobanteEmitido.Emisor", "Issuer data exceeds the maximum length."));
        }

        var montoError = ValidateMontos(montoGravadoIgv, montoExonerado, montoInafecto, montoTotalIgv, montoTotalVenta);
        if (montoError is not null)
        {
            return montoError;
        }

        var fieldError = ValidateOptionalFields(hashFirmaDigital, estadoAceptacion, rutaArchivoXml, rutaArchivoCdr, urlPublicaVerificacion);
        if (fieldError is not null)
        {
            return fieldError;
        }

        return Result.Success(new SunatComprobanteEmitido
        {
            TransaccionId = transaccionId,
            SerieId = serieId,
            NumeroCorrelativo = numeroCorrelativo,
            FechaEmision = fechaEmision ?? DateTime.UtcNow,
            TipoDocIdentidadCliente = tipoDocIdentidadCliente,
            NumeroIdentidadCliente = numeroIdentidadCliente,
            RazonSocialCliente = razonSocialCliente,
            DireccionCliente = string.IsNullOrWhiteSpace(direccionCliente) ? null : direccionCliente,
            EmisorRazonSocial = emisorRazonSocial,
            EmisorRuc = emisorRuc,
            EmisorDireccion = emisorDireccion,
            MontoGravadoIgv = montoGravadoIgv,
            MontoExonerado = montoExonerado,
            MontoInafecto = montoInafecto,
            MontoTotalIgv = montoTotalIgv,
            MontoTotalVenta = montoTotalVenta,
            HashFirmaDigital = hashFirmaDigital,
            EstadoAceptacion = estadoAceptacion,
            RutaArchivoXml = rutaArchivoXml,
            RutaArchivoCdr = rutaArchivoCdr,
            UrlPublicaVerificacion = urlPublicaVerificacion
        });
    }

    public Result Update(
        Guid transaccionId,
        Guid serieId,
        int numeroCorrelativo,
        string tipoDocIdentidadCliente,
        string numeroIdentidadCliente,
        string razonSocialCliente,
        decimal montoGravadoIgv,
        decimal montoExonerado,
        decimal montoTotalIgv,
        decimal montoTotalVenta,
        string? hashFirmaDigital,
        string estadoAceptacion,
        string? rutaArchivoXml,
        string? rutaArchivoCdr,
        string? urlPublicaVerificacion,
        decimal? montoInafecto = null)
    {
        var idError = ValidateIds(transaccionId, serieId, numeroCorrelativo);
        if (idError is not null)
        {
            return idError;
        }

        var clientError = ValidateClientData(tipoDocIdentidadCliente, numeroIdentidadCliente, razonSocialCliente);
        if (clientError is not null)
        {
            return clientError;
        }

        var montoError = ValidateMontos(montoGravadoIgv, montoExonerado, montoInafecto ?? MontoInafecto, montoTotalIgv, montoTotalVenta);
        if (montoError is not null)
        {
            return montoError;
        }

        var fieldError = ValidateOptionalFields(hashFirmaDigital, estadoAceptacion, rutaArchivoXml, rutaArchivoCdr, urlPublicaVerificacion);
        if (fieldError is not null)
        {
            return fieldError;
        }

        TransaccionId = transaccionId;
        SerieId = serieId;
        NumeroCorrelativo = numeroCorrelativo;
        TipoDocIdentidadCliente = tipoDocIdentidadCliente;
        NumeroIdentidadCliente = numeroIdentidadCliente;
        RazonSocialCliente = razonSocialCliente;
        MontoGravadoIgv = montoGravadoIgv;
        MontoExonerado = montoExonerado;
        MontoInafecto = montoInafecto ?? MontoInafecto;
        MontoTotalIgv = montoTotalIgv;
        MontoTotalVenta = montoTotalVenta;
        HashFirmaDigital = hashFirmaDigital;
        EstadoAceptacion = estadoAceptacion;
        RutaArchivoXml = rutaArchivoXml;
        RutaArchivoCdr = rutaArchivoCdr;
        UrlPublicaVerificacion = urlPublicaVerificacion;

        return Result.Success();
    }

    // Same operation under a new number, the rejected one is used up; a corrected customer replaces the stored one
    public Result<SunatComprobanteEmitido> Reemitir(Guid serieId, int numeroCorrelativo, ClienteComprobanteFiscal? cliente = null)
    {
        var nuevo = Copiar(serieId, numeroCorrelativo, cliente ?? new(TipoDocIdentidadCliente, NumeroIdentidadCliente, RazonSocialCliente, DireccionCliente));
        if (nuevo.IsSuccess)
        {
            nuevo.Value.ReemplazaComprobanteId = Id;
            nuevo.Value.AnulaComprobanteId = AnulaComprobanteId;
        }

        return nuevo;
    }

    // Credit note for the full amount, the way to cancel an accepted document once its void deadline passed
    public Result<SunatComprobanteEmitido> CrearNotaDeAnulacion(Guid serieId, int numeroCorrelativo)
    {
        var nota = Copiar(serieId, numeroCorrelativo, new(TipoDocIdentidadCliente, NumeroIdentidadCliente, RazonSocialCliente, DireccionCliente));
        if (nota.IsSuccess)
        {
            nota.Value.AnulaComprobanteId = Id;
        }

        return nota;
    }

    // A credit note SUNAT never saw cannot be dated before the document that replaced the one it credits
    public void ReprogramarEmision(DateTime fechaEmisionUtc) => FechaEmision = fechaEmisionUtc;

    private Result<SunatComprobanteEmitido> Copiar(Guid serieId, int numeroCorrelativo, ClienteComprobanteFiscal cliente) => Create(
        TransaccionId, serieId, numeroCorrelativo,
        cliente.TipoDocumento, cliente.Numero, cliente.Nombre,
        MontoGravadoIgv, MontoExonerado, MontoTotalIgv, MontoTotalVenta,
        null, EstadoComprobanteSunat.NoEnviado, null, null, null,
        DateTime.UtcNow, MontoInafecto, cliente.Direccion,
        EmisorRazonSocial, EmisorRuc, EmisorDireccion);

    // Voiding the sale voids its document locally; reporting the voiding to SUNAT is left to the future OSE/PSE integration
    public Result Anular()
    {
        if (EstadoAceptacion == EstadoComprobanteSunat.Anulado)
        {
            return Result.Failure(Error.Validation("SunatComprobanteEmitido.YaAnulado", "The document is already voided."));
        }

        EstadoAceptacion = EstadoComprobanteSunat.Anulado;
        return Result.Success();
    }

    // Copies what the billing API declared, a locally voided document keeps its Anulado state
    public Result RegistrarRespuestaSunat(
        string? hash,
        string estado,
        string? urlXml,
        string? urlCdr,
        decimal gravado,
        decimal exonerado,
        decimal inafecto,
        decimal igv)
    {
        var error = ValidateMontos(gravado, exonerado, inafecto, igv, MontoTotalVenta)
            ?? ValidateOptionalFields(hash, estado, urlXml, urlCdr, UrlPublicaVerificacion);
        if (error is not null)
        {
            return Result.Failure(error.Error);
        }

        HashFirmaDigital = hash ?? HashFirmaDigital;
        EstadoAceptacion = EstadoAceptacion == EstadoComprobanteSunat.Anulado ? EstadoAceptacion : estado;
        RutaArchivoXml = urlXml ?? RutaArchivoXml;
        RutaArchivoCdr = urlCdr ?? RutaArchivoCdr;
        MontoGravadoIgv = gravado;
        MontoExonerado = exonerado;
        MontoInafecto = inafecto;
        MontoTotalIgv = igv;
        return Result.Success();
    }

    private static Result<SunatComprobanteEmitido>? ValidateIds(Guid transaccionId, Guid serieId, int numeroCorrelativo)
    {
        if (transaccionId == Guid.Empty)
        {
            return Result.Failure<SunatComprobanteEmitido>(Error.Validation("SunatComprobanteEmitido.TransaccionId", "Transaccion ID is required."));
        }

        if (serieId == Guid.Empty)
        {
            return Result.Failure<SunatComprobanteEmitido>(Error.Validation("SunatComprobanteEmitido.SerieId", "Serie ID is required."));
        }

        if (numeroCorrelativo <= 0)
        {
            return Result.Failure<SunatComprobanteEmitido>(Error.Validation("SunatComprobanteEmitido.NumeroCorrelativo", "Numero Correlativo must be greater than zero."));
        }

        return null;
    }

    private static Result<SunatComprobanteEmitido>? ValidateClientData(
        string tipoDocIdentidadCliente, string numeroIdentidadCliente, string razonSocialCliente)
    {
        if (string.IsNullOrWhiteSpace(tipoDocIdentidadCliente))
        {
            return Result.Failure<SunatComprobanteEmitido>(Error.Validation("SunatComprobanteEmitido.TipoDocIdentidadCliente", "Tipo Doc Identidad Cliente is required."));
        }

        if (tipoDocIdentidadCliente.Length > 1)
        {
            return Result.Failure<SunatComprobanteEmitido>(Error.Validation("SunatComprobanteEmitido.TipoDocIdentidadCliente", "Tipo Doc Identidad Cliente must not exceed 1 character."));
        }

        if (string.IsNullOrWhiteSpace(numeroIdentidadCliente))
        {
            return Result.Failure<SunatComprobanteEmitido>(Error.Validation("SunatComprobanteEmitido.NumeroIdentidadCliente", "Numero Identidad Cliente is required."));
        }

        if (numeroIdentidadCliente.Length > 20)
        {
            return Result.Failure<SunatComprobanteEmitido>(Error.Validation("SunatComprobanteEmitido.NumeroIdentidadCliente", "Numero Identidad Cliente must not exceed 20 characters."));
        }

        if (string.IsNullOrWhiteSpace(razonSocialCliente))
        {
            return Result.Failure<SunatComprobanteEmitido>(Error.Validation("SunatComprobanteEmitido.RazonSocialCliente", "Razón Social Cliente is required."));
        }

        if (razonSocialCliente.Length > 200)
        {
            return Result.Failure<SunatComprobanteEmitido>(Error.Validation("SunatComprobanteEmitido.RazonSocialCliente", "Razón Social Cliente must not exceed 200 characters."));
        }

        return null;
    }

    private static Result<SunatComprobanteEmitido>? ValidateMontos(
        decimal montoGravadoIgv, decimal montoExonerado, decimal montoInafecto, decimal montoTotalIgv, decimal montoTotalVenta)
    {
        if (montoGravadoIgv < 0)
        {
            return Result.Failure<SunatComprobanteEmitido>(Error.Validation("SunatComprobanteEmitido.MontoGravadoIgv", "Monto Gravado IGV must be greater than or equal to zero."));
        }

        if (montoExonerado < 0)
        {
            return Result.Failure<SunatComprobanteEmitido>(Error.Validation("SunatComprobanteEmitido.MontoExonerado", "Monto Exonerado must be greater than or equal to zero."));
        }

        if (montoInafecto < 0)
        {
            return Result.Failure<SunatComprobanteEmitido>(Error.Validation("SunatComprobanteEmitido.MontoInafecto", "Monto Inafecto must be greater than or equal to zero."));
        }

        if (montoTotalIgv < 0)
        {
            return Result.Failure<SunatComprobanteEmitido>(Error.Validation("SunatComprobanteEmitido.MontoTotalIgv", "Monto Total IGV must be greater than or equal to zero."));
        }

        if (montoTotalVenta < 0)
        {
            return Result.Failure<SunatComprobanteEmitido>(Error.Validation("SunatComprobanteEmitido.MontoTotalVenta", "Monto Total Venta must be greater than or equal to zero."));
        }

        return null;
    }

    private static Result<SunatComprobanteEmitido>? ValidateOptionalFields(
        string? hashFirmaDigital, string estadoAceptacion,
        string? rutaArchivoXml, string? rutaArchivoCdr, string? urlPublicaVerificacion)
    {
        if (hashFirmaDigital != null && hashFirmaDigital.Length > 255)
        {
            return Result.Failure<SunatComprobanteEmitido>(Error.Validation("SunatComprobanteEmitido.HashFirmaDigital", "Hash Firma Digital must not exceed 255 characters."));
        }

        if (string.IsNullOrWhiteSpace(estadoAceptacion))
        {
            return Result.Failure<SunatComprobanteEmitido>(Error.Validation("SunatComprobanteEmitido.EstadoAceptacion", "Estado Aceptación is required."));
        }

        if (estadoAceptacion.Length > 20)
        {
            return Result.Failure<SunatComprobanteEmitido>(Error.Validation("SunatComprobanteEmitido.EstadoAceptacion", "Estado Aceptación must not exceed 20 characters."));
        }

        if (rutaArchivoXml != null && rutaArchivoXml.Length > 500)
        {
            return Result.Failure<SunatComprobanteEmitido>(Error.Validation("SunatComprobanteEmitido.RutaArchivoXml", "Ruta Archivo XML must not exceed 500 characters."));
        }

        if (rutaArchivoCdr != null && rutaArchivoCdr.Length > 500)
        {
            return Result.Failure<SunatComprobanteEmitido>(Error.Validation("SunatComprobanteEmitido.RutaArchivoCdr", "Ruta Archivo CDR must not exceed 500 characters."));
        }

        if (urlPublicaVerificacion != null && urlPublicaVerificacion.Length > 500)
        {
            return Result.Failure<SunatComprobanteEmitido>(Error.Validation("SunatComprobanteEmitido.UrlPublicaVerificacion", "URL Publica Verificación must not exceed 500 characters."));
        }

        return null;
    }
}
