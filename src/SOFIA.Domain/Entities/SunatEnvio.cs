using SOFIA.Domain.Common;
using SOFIA.Domain.Enums;

namespace SOFIA.Domain.Entities;

// Local delivery state of one comprobante towards the billing API, kept apart from EstadoAceptacion
public sealed class SunatEnvio : BaseEntity
{
    public const int ExternalIdMaxLength = 64;
    public const int RutaMaxLength = 100;
    public const int CodigoMaxLength = 100;
    public const int DocumentTypeLength = 2;
    public const int SeriesLength = 4;
    public const int FullNumberMaxLength = 20;
    public const int DigestValueMaxLength = 100;
    public const int SunatCodeMaxLength = 10;
    public const int SunatMessageMaxLength = 500;

    // Answer of the billing API when SUNAT no longer takes the void, a credit note is needed instead
    public const string BajaFueraDePlazo = "Void.Document.DeadlineExceeded";
    public const string AnuladoConNota = "Sunat.Baja.NotaCredito";

    private static readonly TimeSpan SiguienteConsulta = TimeSpan.FromMinutes(1);

    private SunatEnvio() { }

    public Guid ComprobanteId { get; private set; }

    // Idempotency key of the billing API, it never changes
    public string ExternalId { get; private set; } = string.Empty;
    public string Ruta { get; private set; } = string.Empty;
    public string PayloadJson { get; private set; } = string.Empty;
    public string DocumentType { get; private set; } = string.Empty;
    public string Series { get; private set; } = string.Empty;
    public int Number { get; private set; }
    public Guid? DocumentoApiId { get; private set; }
    public EstadoEnvioSunat Estado { get; private set; }

    // Backoff counter, reset by every answer
    public int Intentos { get; private set; }

    // Cumulative counter, never reset
    public int IntentosTotales { get; private set; }
    public DateTime ProximoIntentoUtc { get; private set; }
    public string? UltimoCodigo { get; private set; }

    // Set once the void phase starts, so a manual retry goes back to it
    public bool EsBaja { get; private set; }
    public string? FullNumber { get; private set; }
    public string? DigestValue { get; private set; }
    public string? SunatCode { get; private set; }
    public string? SunatMessage { get; private set; }
    public string? WarningsJson { get; private set; }
    public DateTime? SentAtUtc { get; private set; }
    public DateTime? AcceptedAtUtc { get; private set; }

    // States the worker picks up
    public bool EstaEnCola => Estado is EstadoEnvioSunat.Pendiente or EstadoEnvioSunat.EnProceso or EstadoEnvioSunat.BajaEnCurso;

    // Final states, nothing reprocesses them
    public bool EstaCerrado => Estado is EstadoEnvioSunat.Rechazado or EstadoEnvioSunat.DadoDeBaja;

    // The void came too late, so only a credit note can cancel the document
    public bool RequiereNotaDeAnulacion => Estado == EstadoEnvioSunat.Fallido && EsBaja && UltimoCodigo == BajaFueraDePlazo;

    // True when the stored payload must be posted, otherwise the document is only queried or voided
    public bool RequiereEmision => Estado == EstadoEnvioSunat.Pendiente || (Estado == EstadoEnvioSunat.EnProceso && DocumentoApiId is null);

    // The payload is stored once so every retry sends exactly the same request
    public static Result<SunatEnvio> Create(
        Guid empresaId,
        Guid comprobanteId,
        string externalId,
        string ruta,
        string payloadJson,
        string documentType,
        string series,
        int number)
    {
        if (empresaId == Guid.Empty || comprobanteId == Guid.Empty)
        {
            return Result.Failure<SunatEnvio>(Error.Validation("SunatEnvio.Referencia.Requerida", "Company and document are required."));
        }

        if (string.IsNullOrWhiteSpace(externalId) || externalId.Length > ExternalIdMaxLength)
        {
            return Result.Failure<SunatEnvio>(Error.Validation("SunatEnvio.ExternalId.Invalido", "The external id is required and limited to 64 characters."));
        }

        if (!EsPeticionValida(ruta, payloadJson))
        {
            return Result.Failure<SunatEnvio>(Error.Validation("SunatEnvio.Peticion.Invalida", "Route and payload are required."));
        }

        if (documentType?.Length != DocumentTypeLength || series?.Length != SeriesLength || number <= 0)
        {
            return Result.Failure<SunatEnvio>(Error.Validation("SunatEnvio.Numeracion.Invalida", "Document type, series and number are required."));
        }

        return Result.Success(new SunatEnvio
        {
            TenantId = empresaId,
            ComprobanteId = comprobanteId,
            ExternalId = externalId,
            Ruta = ruta,
            PayloadJson = payloadJson,
            DocumentType = documentType,
            Series = series,
            Number = number,
            Estado = EstadoEnvioSunat.Pendiente,
            ProximoIntentoUtc = DateTime.UtcNow
        });
    }

    // Records an answer of the billing API (or a definitive local failure) and moves to the given state
    public Result Registrar(EstadoEnvioSunat estado, Guid? documentoApiId, string? codigo)
    {
        if (!PuedePasarA(estado))
        {
            return Result.Failure(Error.Conflict("SunatEnvio.Estado.TransicionInvalida", $"Cannot go from {Estado} to {estado}."), 409);
        }

        var ahora = DateTime.UtcNow;
        Estado = estado;
        DocumentoApiId = documentoApiId ?? DocumentoApiId;
        UltimoCodigo = Recortar(codigo, CodigoMaxLength);
        Intentos = 0;
        IntentosTotales++;
        ProximoIntentoUtc = ahora + SiguienteConsulta;

        if (documentoApiId is not null)
        {
            SentAtUtc ??= ahora;
        }

        if (estado is EstadoEnvioSunat.Aceptado or EstadoEnvioSunat.Observado)
        {
            AcceptedAtUtc ??= ahora;
        }

        return Result.Success();
    }

    // Keeps what the API told about the document, a missing value never erases a stored one
    public void RegistrarDetalleSunat(string? fullNumber, string? digestValue, string? sunatCode, string? sunatMessage, string? warningsJson)
    {
        FullNumber = Recortar(fullNumber, FullNumberMaxLength) ?? FullNumber;
        DigestValue = Recortar(digestValue, DigestValueMaxLength) ?? DigestValue;
        SunatCode = Recortar(sunatCode, SunatCodeMaxLength) ?? SunatCode;
        SunatMessage = Recortar(sunatMessage, SunatMessageMaxLength) ?? SunatMessage;
        WarningsJson = warningsJson ?? WarningsJson;
    }

    // Transient outcome: same state, exponential backoff from 30 seconds up to 2 hours
    public Result Reintentar(string? codigo, TimeSpan? espera = null)
    {
        if (!EstaEnCola)
        {
            return Result.Failure(Error.Conflict("SunatEnvio.Estado.TransicionInvalida", $"A delivery in {Estado} is not retried."), 409);
        }

        Intentos++;
        IntentosTotales++;
        UltimoCodigo = Recortar(codigo, CodigoMaxLength);
        ProximoIntentoUtc = DateTime.UtcNow + (espera ?? TimeSpan.FromSeconds(Math.Min(30 * Math.Pow(2, Math.Min(Intentos - 1, 10)), 7200)));
        return Result.Success();
    }

    // A document accepted by SUNAT and voided locally must also be voided there
    public Result SolicitarBaja()
    {
        if (Estado is not (EstadoEnvioSunat.Aceptado or EstadoEnvioSunat.Observado))
        {
            return Result.Failure(Error.Conflict("SunatEnvio.Estado.TransicionInvalida", $"A delivery in {Estado} cannot be voided."), 409);
        }

        EsBaja = true;
        Reencolar(EstadoEnvioSunat.BajaEnCurso);
        return Result.Success();
    }

    // The document stays accepted in SUNAT and the credit note cancels it, so the void is over
    public Result CerrarBajaConNota()
    {
        if (!RequiereNotaDeAnulacion)
        {
            return Result.Failure(Error.Conflict("SunatEnvio.NotaAnulacion.NoPermitida", "Only a document whose void deadline passed is cancelled with a credit note."), 409);
        }

        Estado = EstadoEnvioSunat.Aceptado;
        EsBaja = false;
        UltimoCodigo = AnuladoConNota;
        return Result.Success();
    }

    // Asked by a user, the value says whether the payload may be rebuilt before sending again
    public Result<bool> ReintentarManualmente()
    {
        if (Estado == EstadoEnvioSunat.Pendiente)
        {
            Despertar();
            return Result.Success(false);
        }

        if (Estado != EstadoEnvioSunat.Fallido)
        {
            return Result.Failure<bool>(Error.Conflict("SunatEnvio.Reintento.NoPermitido", "Only a failed or pending delivery can be retried."), 409);
        }

        Reencolar(EsBaja ? EstadoEnvioSunat.BajaEnCurso : EstadoEnvioSunat.Pendiente);
        return Result.Success(!EsBaja && DocumentoApiId is null);
    }

    // Only before the API knows the document, the external id stays the same
    public Result ActualizarPayload(string ruta, string payloadJson)
    {
        if (Estado != EstadoEnvioSunat.Pendiente || DocumentoApiId is not null)
        {
            return Result.Failure(Error.Conflict("SunatEnvio.Payload.NoEditable", "The payload of a sent document cannot change."), 409);
        }

        if (!EsPeticionValida(ruta, payloadJson))
        {
            return Result.Failure(Error.Validation("SunatEnvio.Peticion.Invalida", "Route and payload are required."));
        }

        Ruta = ruta;
        PayloadJson = payloadJson;
        return Result.Success();
    }

    // Brings queued work forward, closed or settled deliveries are left untouched
    public void Despertar()
    {
        if (EstaEnCola)
        {
            ProximoIntentoUtc = DateTime.UtcNow;
        }
    }

    // Answers only move queued work, a void in progress ends voided or failed
    private bool PuedePasarA(EstadoEnvioSunat destino) => Estado == EstadoEnvioSunat.BajaEnCurso
        ? destino is EstadoEnvioSunat.DadoDeBaja or EstadoEnvioSunat.Fallido
        : EstaEnCola && destino is EstadoEnvioSunat.EnProceso or EstadoEnvioSunat.Aceptado or EstadoEnvioSunat.Observado
            or EstadoEnvioSunat.Rechazado or EstadoEnvioSunat.Fallido or EstadoEnvioSunat.DadoDeBaja;

    private void Reencolar(EstadoEnvioSunat estado)
    {
        Estado = estado;
        UltimoCodigo = null;
        Intentos = 0;
        ProximoIntentoUtc = DateTime.UtcNow;
    }

    private static bool EsPeticionValida(string ruta, string payloadJson) =>
        !string.IsNullOrWhiteSpace(ruta) && ruta.Length <= RutaMaxLength && !string.IsNullOrWhiteSpace(payloadJson);

    private static string? Recortar(string? valor, int maximo) => valor is not null && valor.Length > maximo ? valor[..maximo] : valor;
}
