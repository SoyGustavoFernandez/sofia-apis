using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace SOFIA.IntegrationTests.Sunat;

// In-memory stand-in of sunat-billing-api: documents are idempotent by externalId per API key and a test may take over any request
internal sealed class FakeSunatBillingApi
{
    public const string Accepted = "Accepted";
    public const string Pending = "Pending";
    public const string Rejected = "Rejected";
    public const string Voided = "Voided";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly Lock _lock = new();
    private readonly Dictionary<(string ApiKey, string ExternalId), FakeSunatDocument> _porExternalId = [];
    private readonly Dictionary<Guid, FakeSunatDocument> _porId = [];
    private readonly ConcurrentQueue<RecordedSunatRequest> _requests = new();

    // Returns the answer of a request it takes over, or null to let the fake answer as the API does
    public Func<RecordedSunatRequest, CancellationToken, Task<HttpResponseMessage?>>? Interceptor { get; set; }

    // Status and SUNAT notes given to the next issued documents
    public string EstadoInicial { get; set; } = Accepted;
    public IReadOnlyList<string>? NotasIniciales { get; set; }

    public void Reiniciar()
    {
        Interceptor = null;
        EstadoInicial = Accepted;
        NotasIniciales = null;
    }

    public IReadOnlyList<RecordedSunatRequest> RequestsDe(string apiKey) => [.. _requests.Where(r => r.ApiKey == apiKey)];

    public IReadOnlyList<FakeSunatDocument> DocumentosDe(string apiKey)
    {
        lock (_lock)
        {
            return [.. _porId.Values.Where(d => d.ApiKey == apiKey)];
        }
    }

    public void CambiarEstado(Guid documentoId, string estado)
    {
        lock (_lock)
        {
            _porId[documentoId].Status = estado;
        }
    }

    public async Task<HttpResponseMessage> ResponderAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var recorded = new RecordedSunatRequest(
            request.Method,
            request.RequestUri!,
            request.Headers.TryGetValues("X-Api-Key", out var values) ? values.Single() : null,
            [.. request.Headers.Select(h => h.Key)],
            request.Content?.Headers.ContentType?.ToString(),
            request.Content is null ? null : await request.Content.ReadAsByteArrayAsync(cancellationToken));
        _requests.Enqueue(recorded);

        if (Interceptor is { } interceptor && await interceptor(recorded, cancellationToken) is { } tomada)
        {
            return tomada;
        }

        return Responder(recorded);
    }

    // Stores the document the way the API does before answering, so a lost answer can be simulated
    public FakeSunatDocument Registrar(RecordedSunatRequest request)
    {
        using var cuerpo = JsonDocument.Parse(request.Body!);
        var raiz = cuerpo.RootElement;
        var externalId = raiz.GetProperty("externalId").GetString()!;
        lock (_lock)
        {
            if (_porExternalId.TryGetValue((request.ApiKey!, externalId), out var existente))
            {
                return existente;
            }

            var gravadas = 0m;
            var exoneradas = 0m;
            var inafectas = 0m;
            foreach (var linea in raiz.GetProperty("lines").EnumerateArray())
            {
                var importe = Math.Round(linea.GetProperty("quantity").GetDecimal() * linea.GetProperty("unitPrice").GetDecimal(), 2, MidpointRounding.AwayFromZero);
                switch (linea.GetProperty("taxType").GetString())
                {
                    case "exempt":
                        exoneradas += importe;
                        break;
                    case "unaffected":
                        inafectas += importe;
                        break;
                    default:
                        gravadas += importe;
                        break;
                }
            }

            var baseGravada = Math.Round(gravadas / 1.18m, 2, MidpointRounding.AwayFromZero);
            var documento = new FakeSunatDocument
            {
                Id = Guid.NewGuid(),
                ApiKey = request.ApiKey!,
                ExternalId = externalId,
                DocumentType = raiz.TryGetProperty("documentType", out var tipo) ? tipo.GetString()! : "07",
                Series = raiz.GetProperty("series").GetString()!,
                Number = raiz.GetProperty("number").GetInt32(),
                Taxable = baseGravada,
                Igv = gravadas - baseGravada,
                Exempt = exoneradas,
                Unaffected = inafectas,
                DigestValue = Convert.ToBase64String(Guid.NewGuid().ToByteArray()),
                Status = EstadoInicial,
                Notes = NotasIniciales
            };
            _porExternalId[(documento.ApiKey, externalId)] = documento;
            _porId[documento.Id] = documento;
            return documento;
        }
    }

    public HttpResponseMessage Responder(RecordedSunatRequest request)
    {
        if (string.IsNullOrEmpty(request.ApiKey))
        {
            return Problema(HttpStatusCode.Unauthorized, "Auth.ApiKey.Missing");
        }

        var ruta = request.Uri.AbsolutePath.TrimEnd('/');
        if (request.Method == HttpMethod.Post && ruta is "/api/v1/documents/invoices" or "/api/v1/documents/credit-notes")
        {
            return Respuesta(HttpStatusCode.Created, Documento(Registrar(request)));
        }

        if (request.Method == HttpMethod.Post && ruta == "/api/v1/documents/voided")
        {
            return Anular(request);
        }

        var partes = ruta.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (request.Method != HttpMethod.Get || partes.Length < 4 || partes[2] != "documents" || !Guid.TryParse(partes[3], out var id))
        {
            return Problema(HttpStatusCode.NotFound, "Route.NotFound");
        }

        FakeSunatDocument? documento;
        lock (_lock)
        {
            documento = _porId.TryGetValue(id, out var encontrado) && encontrado.ApiKey == request.ApiKey ? encontrado : null;
        }

        if (documento is null)
        {
            return Problema(HttpStatusCode.NotFound, "Document.NotFound");
        }

        return partes.Length == 4
            ? Respuesta(HttpStatusCode.OK, Documento(documento))
            : partes[4] switch
            {
                "xml" => Archivo($"<Invoice>{documento.FullNumber}</Invoice>", "application/xml", $"{documento.FullNumber}.xml"),
                "cdr" => Archivo($"PK-{documento.FullNumber}", "application/zip", $"R-{documento.FullNumber}.zip"),
                "pdf" => Archivo($"%PDF-1.7 {Formato(request.Uri)} {documento.FullNumber}", "application/pdf", $"{documento.FullNumber}.pdf"),
                _ => Problema(HttpStatusCode.NotFound, "Route.NotFound")
            };
    }

    public static string? Formato(Uri uri) =>
        uri.Query.TrimStart('?').Split('&').Select(p => p.Split('=')).Where(p => p.Length == 2 && p[0] == "format").Select(p => p[1]).FirstOrDefault();

    public static HttpResponseMessage Problema(HttpStatusCode status, string code) =>
        Respuesta(status, new { type = "about:blank", title = code, status = (int)status, code, detail = $"Fake {code}" });

    // The void is accepted at once and SUNAT answers later, like the RA ticket flow
    private HttpResponseMessage Anular(RecordedSunatRequest request)
    {
        using var cuerpo = JsonDocument.Parse(request.Body);
        var externalId = cuerpo.RootElement.GetProperty("externalId").GetString();
        var ids = cuerpo.RootElement.GetProperty("documents").EnumerateArray().Select(d => d.GetProperty("documentId").GetGuid()).ToList();
        lock (_lock)
        {
            foreach (var id in ids.Where(i => _porId.TryGetValue(i, out var d) && d.ApiKey == request.ApiKey))
            {
                _porId[id].Status = Voided;
            }
        }

        return Respuesta(HttpStatusCode.Accepted, new
        {
            externalId,
            batches = new[] { new { id = Guid.NewGuid(), externalId, kind = "RA", status = "AwaitingTicket", documentIds = ids } }
        });
    }

    private static object Documento(FakeSunatDocument d) => new
    {
        id = d.Id,
        externalId = d.ExternalId,
        documentType = d.DocumentType,
        series = d.Series,
        number = d.Number,
        fullNumber = d.FullNumber,
        status = d.Status,
        totals = new { taxableAmount = d.Taxable, exemptAmount = d.Exempt, unaffectedAmount = d.Unaffected, freeAmount = 0m, igvAmount = d.Igv, totalAmount = d.Total },
        digestValue = d.DigestValue,
        sunat = d.Status == Pending ? null : new { responseCode = d.Status == Rejected ? "2800" : "0", description = $"Fake {d.Status} {d.FullNumber}", notes = d.Notes },
        links = new { self = $"/api/v1/documents/{d.Id}", xml = $"/api/v1/documents/{d.Id}/xml", cdr = $"/api/v1/documents/{d.Id}/cdr", pdf = $"/api/v1/documents/{d.Id}/pdf" }
    };

    private static HttpResponseMessage Respuesta(HttpStatusCode status, object cuerpo) =>
        new(status) { Content = JsonContent.Create(cuerpo, options: Json) };

    private static HttpResponseMessage Archivo(string contenido, string tipo, string nombre)
    {
        var respuesta = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes(contenido)) };
        respuesta.Content.Headers.ContentType = new MediaTypeHeaderValue(tipo);
        respuesta.Content.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment") { FileName = nombre };
        return respuesta;
    }
}
