using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Sunat.Contracts;
using SOFIA.Domain.Enums;

namespace SOFIA.Infrastructure.Sunat;

// Typed HttpClient without a logger of its own: keys and bodies must never reach the logs
public sealed class SunatBillingClient(HttpClient http) : ISunatBillingClient
{
    public const string ApiKeyHeader = "X-Api-Key";

    public bool Habilitado => http.BaseAddress is not null;

    public Task<SunatApiResponse<SunatDocumentResponse>> EmitirAsync(string ruta, string payloadJson, string apiKey, CancellationToken cancellationToken) =>
        SunatRutas.EsDeEmision(ruta)
            ? JsonAsync<SunatDocumentResponse>(HttpMethod.Post, ruta, payloadJson, apiKey, EsCompleto, cancellationToken)
            : Task.FromResult(SunatApiResponse<SunatDocumentResponse>.Failure(400, "Sunat.Ruta.Invalida", "The route is not an issue route."));

    public Task<SunatApiResponse<SunatVoidResponse>> AnularAsync(SunatVoidRequest baja, string apiKey, CancellationToken cancellationToken) =>
        JsonAsync<SunatVoidResponse>(
            HttpMethod.Post, "api/v1/documents/voided", SunatJson.Serialize(baja), apiKey,
            r => r.Batches is { Count: > 0 } lotes && lotes.All(EsCompleto), cancellationToken);

    public Task<SunatApiResponse<SunatVoidBatch>> ConsultarBajaAsync(Guid loteId, string apiKey, CancellationToken cancellationToken) =>
        JsonAsync<SunatVoidBatch>(HttpMethod.Get, $"api/v1/documents/voided/{loteId:D}", null, apiKey, EsCompleto, cancellationToken);

    public Task<SunatApiResponse<SunatDocumentResponse>> ConsultarAsync(Guid documentoId, string apiKey, CancellationToken cancellationToken) =>
        JsonAsync<SunatDocumentResponse>(HttpMethod.Get, $"api/v1/documents/{documentoId:D}", null, apiKey, EsCompleto, cancellationToken);

    public Task<SunatApiResponse<SunatFile>> DescargarXmlAsync(Guid documentoId, string apiKey, CancellationToken cancellationToken) =>
        ArchivoAsync($"api/v1/documents/{documentoId:D}/xml", $"{documentoId:D}.xml", apiKey, cancellationToken);

    public Task<SunatApiResponse<SunatFile>> DescargarCdrAsync(Guid documentoId, string apiKey, CancellationToken cancellationToken) =>
        ArchivoAsync($"api/v1/documents/{documentoId:D}/cdr", $"R-{documentoId:D}.zip", apiKey, cancellationToken);

    public Task<SunatApiResponse<SunatFile>> DescargarPdfAsync(Guid documentoId, string formato, string apiKey, CancellationToken cancellationToken) =>
        FormatoImpresion.EsValido(formato)
            ? ArchivoAsync($"api/v1/documents/{documentoId:D}/pdf?format={formato}", $"{documentoId:D}.pdf", apiKey, cancellationToken)
            : Task.FromResult(SunatApiResponse<SunatFile>.Failure(400, "Document.Pdf.Format.Invalid", "The format must be a4, ticket80 or ticket58."));

    private static bool EsCompleto(SunatDocumentResponse documento) => documento.Id != Guid.Empty && !string.IsNullOrEmpty(documento.Status);

    private static bool EsCompleto(SunatVoidBatch? lote) => lote is not null && lote.Id != Guid.Empty && !string.IsNullOrEmpty(lote.Status);

    private Task<SunatApiResponse<T>> JsonAsync<T>(
        HttpMethod metodo, string ruta, string? json, string apiKey, Func<T, bool> completo, CancellationToken cancellationToken)
        where T : class =>
        EnviarAsync(metodo, ruta, json, apiKey, async (response, ct) =>
        {
            var cuerpo = await response.Content.ReadAsByteArrayAsync(ct);
            var valor = JsonSerializer.Deserialize<T>(cuerpo, SunatJson.Options);

            // A success that cannot be understood says nothing about the document
            return valor is not null && completo(valor)
                ? SunatApiResponse<T>.Success((int)response.StatusCode, valor)
                : RespuestaIlegible<T>();
        }, cancellationToken);

    private Task<SunatApiResponse<SunatFile>> ArchivoAsync(string ruta, string nombrePorDefecto, string apiKey, CancellationToken cancellationToken) =>
        EnviarAsync(HttpMethod.Get, ruta, null, apiKey, async (response, ct) =>
        {
            var contenido = await response.Content.ReadAsByteArrayAsync(ct);
            if (contenido.Length == 0)
            {
                return RespuestaIlegible<SunatFile>();
            }

            var disposition = response.Content.Headers.ContentDisposition;
            var nombre = (disposition?.FileNameStar ?? disposition?.FileName)?.Trim('"');
            return SunatApiResponse<SunatFile>.Success((int)response.StatusCode, new SunatFile(
                contenido,
                response.Content.Headers.ContentType?.MediaType ?? "application/octet-stream",
                string.IsNullOrWhiteSpace(nombre) ? nombrePorDefecto : Path.GetFileName(nombre)));
        }, cancellationToken);

    private async Task<SunatApiResponse<T>> EnviarAsync<T>(
        HttpMethod metodo,
        string ruta,
        string? json,
        string apiKey,
        Func<HttpResponseMessage, CancellationToken, Task<SunatApiResponse<T>>> leer,
        CancellationToken cancellationToken)
        where T : class
    {
        if (!Habilitado)
        {
            return SunatApiResponse<T>.Failure(503, "Sunat.Integracion.Desactivada", "The billing integration is not configured.");
        }

        // Checked here because a header error would quote the value
        if (string.IsNullOrEmpty(apiKey) || apiKey.Any(c => c is < '!' or > '~'))
        {
            return SunatApiResponse<T>.Failure(401, "Sunat.ApiKey.Invalida", "The API key of the company is missing or malformed.");
        }

        using var request = new HttpRequestMessage(metodo, ruta);
        request.Headers.Add(ApiKeyHeader, apiKey);
        if (json is not null)
        {
            request.Content = new ByteArrayContent(Encoding.UTF8.GetBytes(json));
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" };
        }

        try
        {
            using var response = await http.SendAsync(request, cancellationToken);
            return response.IsSuccessStatusCode
                ? await leer(response, cancellationToken)
                : await ProblemaAsync<T>(response, cancellationToken);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return SunatApiResponse<T>.Unknown("Sunat.Api.Timeout", "The billing API did not answer in time.");
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            return SunatApiResponse<T>.Unknown("Sunat.Api.SinConexion", "The connection with the billing API failed.");
        }
        catch (JsonException)
        {
            return RespuestaIlegible<T>();
        }
    }

    private static SunatApiResponse<T> RespuestaIlegible<T>()
        where T : class =>
        SunatApiResponse<T>.Unknown("Sunat.Api.RespuestaInvalida", "The answer of the billing API could not be read.");

    // Errors come as ProblemDetails with a stable "code" extension
    private static async Task<SunatApiResponse<T>> ProblemaAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
        where T : class
    {
        var status = (int)response.StatusCode;
        var texto = await response.Content.ReadAsStringAsync(cancellationToken);
        string? codigo = null;
        string? detalle = null;
        var errores = new List<string>();

        try
        {
            using var problema = JsonDocument.Parse(texto);
            var raiz = problema.RootElement;
            if (raiz.ValueKind == JsonValueKind.Object)
            {
                codigo = Texto(raiz, "code");
                detalle = Texto(raiz, "detail");
                if (raiz.TryGetProperty("errors", out var campos) && campos.ValueKind == JsonValueKind.Object)
                {
                    errores.AddRange(campos.EnumerateObject()
                        .Where(campo => campo.Value.ValueKind == JsonValueKind.Array)
                        .SelectMany(campo => campo.Value.EnumerateArray().Select(valor => $"{campo.Name}: {valor}")));
                }
            }
        }
        catch (JsonException)
        {
            // Proxies answer HTML or nothing, the status alone is enough
        }

        var retryAfter = response.Headers.RetryAfter;
        var espera = retryAfter?.Delta
            ?? (retryAfter?.Date is { } fecha && fecha > DateTimeOffset.UtcNow ? fecha - DateTimeOffset.UtcNow : null);

        return SunatApiResponse<T>.Failure(
            status,
            string.IsNullOrWhiteSpace(codigo) ? "Sunat.Api.ErrorHttp" : codigo,
            string.IsNullOrWhiteSpace(detalle) ? $"The billing API answered HTTP {status}." : detalle,
            espera,
            errores);
    }

    private static string? Texto(JsonElement objeto, string nombre) =>
        objeto.TryGetProperty(nombre, out var valor) && valor.ValueKind == JsonValueKind.String ? valor.GetString() : null;
}
