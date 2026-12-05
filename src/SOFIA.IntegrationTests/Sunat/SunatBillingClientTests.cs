using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SOFIA.Application.Sunat.Contracts;
using SOFIA.Infrastructure.Sunat;

namespace SOFIA.IntegrationTests.Sunat;

public class SunatBillingClientTests
{
    private static readonly Guid DocumentId = Guid.NewGuid();
    private static readonly string ApiKey = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));

    private static (SunatBillingClient Client, RecordingSunatHandler Handler) Build(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond, string baseUrl = "https://billing.test/api-root/")
    {
        var handler = new RecordingSunatHandler(respond);
        return (new SunatBillingClient(new HttpClient(handler) { BaseAddress = new Uri(baseUrl) }), handler);
    }

    private static (SunatBillingClient Client, RecordingSunatHandler Handler) Answering(HttpStatusCode status, string body, string mediaType = "application/json") =>
        Build((_, _) => Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, mediaType) }));

    private static string DocumentJson(string status = "Accepted") => JsonSerializer.Serialize(new { id = DocumentId, status, externalId = "sale-1" });

    [Theory]
    [InlineData(SunatRutas.Invoices)]
    [InlineData(SunatRutas.CreditNotes)]
    [InlineData(SunatRutas.DebitNotes)]
    public async Task EmitirAsync_StoredPayload_PostsTheSameBytesWithTheKeyOnTheRequest(string route)
    {
        var (client, handler) = Answering(HttpStatusCode.Created, DocumentJson());
        const string payload = /*lang=json,strict*/ """{"externalId":"sale-1",  "reason":"Devolución"}""";

        var response = await client.EmitirAsync(route, payload, ApiKey, CancellationToken.None);

        _ = response.IsSuccess.Should().BeTrue();
        _ = response.Status.Should().Be(201);
        _ = response.Value!.Id.Should().Be(DocumentId);
        var request = handler.Requests.Should().ContainSingle().Subject;
        _ = request.Method.Should().Be(HttpMethod.Post);
        _ = request.Uri.AbsoluteUri.Should().Be($"https://billing.test/api-root/{route}");
        _ = request.ApiKey.Should().Be(ApiKey);
        _ = request.ContentType.Should().Be("application/json; charset=utf-8");
        _ = request.Body.Should().Equal(Encoding.UTF8.GetBytes(payload));
        _ = request.HeaderNames.Should().BeEquivalentTo("X-Api-Key");
    }

    [Fact]
    public async Task EmitirAsync_UnknownRoute_SendsNothing()
    {
        var (client, handler) = Answering(HttpStatusCode.OK, DocumentJson());

        var response = await client.EmitirAsync("https://other.test/steal", "{}", ApiKey, CancellationToken.None);

        _ = response.Result.Error.Code.Should().Be("Sunat.Ruta.Invalida");
        _ = response.IsTransient.Should().BeFalse();
        _ = handler.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task AnularAsync_Request_PostsTheVoidShapeAndReadsTheBatches()
    {
        var batchId = Guid.NewGuid();
        var (client, handler) = Answering(
            HttpStatusCode.Accepted,
            JsonSerializer.Serialize(new { externalId = "baja-1", batches = new[] { new { id = batchId, status = "Pending", documentIds = new[] { DocumentId } } } }));

        var response = await client.AnularAsync(
            new SunatVoidRequest("baja-1", [new SunatVoidItem(DocumentId, "Error de digitacion")]), ApiKey, CancellationToken.None);

        _ = response.Value!.Batches.Should().ContainSingle().Which.Id.Should().Be(batchId);
        var request = handler.Requests.Single();
        _ = request.Uri.AbsolutePath.Should().Be("/api-root/api/v1/documents/voided");
        _ = Encoding.UTF8.GetString(request.Body!).Should().Be(
            $$"""{"externalId":"baja-1","documents":[{"documentId":"{{DocumentId}}","reason":"Error de digitacion"}]}""");
    }

    [Fact]
    public async Task ConsultarAsync_Queries_UseTheirRoutesWithoutBody()
    {
        var batchId = Guid.NewGuid();
        var (client, handler) = Build((request, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(request.RequestUri!.AbsolutePath.Contains("voided", StringComparison.Ordinal)
                ? JsonSerializer.Serialize(new { id = batchId, status = "Accepted" })
                : DocumentJson())
        }));

        var document = await client.ConsultarAsync(DocumentId, ApiKey, CancellationToken.None);
        var batch = await client.ConsultarBajaAsync(batchId, ApiKey, CancellationToken.None);

        _ = document.IsSuccess.Should().BeTrue();
        _ = batch.Value!.Status.Should().Be(SunatVoidStatus.Accepted);
        _ = handler.Requests.Select(r => r.Uri.AbsolutePath).Should().Equal(
            $"/api-root/api/v1/documents/{DocumentId}", $"/api-root/api/v1/documents/voided/{batchId}");
        _ = handler.Requests.Should().OnlyContain(r => r.Method == HttpMethod.Get && r.Body == null && r.ApiKey == ApiKey);
    }

    [Theory]
    [InlineData("a4")]
    [InlineData("ticket80")]
    [InlineData("ticket58")]
    public async Task DescargarPdfAsync_Format_SendsItInTheQueryAndReturnsTheFile(string format)
    {
        byte[] content = [1, 2, 3];
        var (client, handler) = Build((_, _) =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(content) };
            response.Content.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            response.Content.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment") { FileName = "\"B001-1.pdf\"" };
            return Task.FromResult(response);
        });

        var file = await client.DescargarPdfAsync(DocumentId, format, ApiKey, CancellationToken.None);

        _ = file.Value!.Content.Should().Equal(content);
        _ = file.Value.ContentType.Should().Be("application/pdf");
        _ = file.Value.FileName.Should().Be("B001-1.pdf");
        _ = handler.Requests.Single().Uri.PathAndQuery.Should().Be($"/api-root/api/v1/documents/{DocumentId}/pdf?format={format}");
    }

    [Theory]
    [InlineData("letter")]
    [InlineData("a4&x=1")]
    [InlineData("")]
    public async Task DescargarPdfAsync_InvalidFormat_FailsWithoutCalling(string format)
    {
        var (client, handler) = Answering(HttpStatusCode.OK, "pdf");

        var response = await client.DescargarPdfAsync(DocumentId, format, ApiKey, CancellationToken.None);

        _ = response.Result.Error.Code.Should().Be("Document.Pdf.Format.Invalid");
        _ = response.Result.StatusCode.Should().Be(400);
        _ = handler.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task Descargar_XmlAndCdr_UseTheirRoutesAndFallbackNames()
    {
        var (client, handler) = Answering(HttpStatusCode.OK, "<xml/>", "application/xml");

        var xml = await client.DescargarXmlAsync(DocumentId, ApiKey, CancellationToken.None);
        var cdr = await client.DescargarCdrAsync(DocumentId, ApiKey, CancellationToken.None);

        _ = xml.Value!.FileName.Should().Be($"{DocumentId}.xml");
        _ = cdr.Value!.FileName.Should().Be($"R-{DocumentId}.zip");
        _ = handler.Requests.Select(r => r.Uri.AbsolutePath).Should().Equal(
            $"/api-root/api/v1/documents/{DocumentId}/xml", $"/api-root/api/v1/documents/{DocumentId}/cdr");
    }

    [Fact]
    public async Task DescargarCdrAsync_NotAvailable_KeepsTheApiCode()
    {
        var (client, _) = Answering(HttpStatusCode.NotFound, /*lang=json,strict*/ """{"code":"Document.Cdr.NotAvailable","detail":"No CDR yet."}""", "application/problem+json");

        var response = await client.DescargarCdrAsync(DocumentId, ApiKey, CancellationToken.None);

        _ = response.Result.Error.Code.Should().Be("Document.Cdr.NotAvailable");
        _ = response.Result.Error.Message.Should().Be("No CDR yet.");
        _ = response.Result.StatusCode.Should().Be(404);
        _ = response.IsTransient.Should().BeFalse();
    }

    [Fact]
    public async Task EmitirAsync_ValidationProblem_MapsCodeAndFieldErrors()
    {
        var (client, _) = Answering(
            HttpStatusCode.BadRequest,
                                 /*lang=json,strict*/
                                 """{"status":400,"code":"Request.Validation","detail":"One or more fields are invalid.","errors":{"series":["Document.Series.Invalid"],"lines[0].unitPrice":["Document.Line.UnitPrice.NotPositive"]}}""",
            "application/problem+json");

        var response = await client.EmitirAsync(SunatRutas.Invoices, "{}", ApiKey, CancellationToken.None);

        _ = response.Status.Should().Be(400);
        _ = response.Result.Error.Code.Should().Be("Request.Validation");
        _ = response.ValidationErrors.Should().Equal("series: Document.Series.Invalid", "lines[0].unitPrice: Document.Line.UnitPrice.NotPositive");
        _ = response.IsTransient.Should().BeFalse();
        _ = response.OutcomeUnknown.Should().BeFalse();
    }

    [Theory]
    [InlineData("<html>Bad gateway</html>")]
    [InlineData("")]
    [InlineData("[1]")]
    [InlineData(/*lang=json,strict*/ """{"code":5}""")]
    public async Task EmitirAsync_ErrorWithoutProblemCode_UsesAGenericCode(string body)
    {
        var (client, _) = Answering(HttpStatusCode.BadGateway, body, "text/html");

        var response = await client.EmitirAsync(SunatRutas.Invoices, "{}", ApiKey, CancellationToken.None);

        _ = response.Result.Error.Code.Should().Be("Sunat.Api.ErrorHttp");
        _ = response.Status.Should().Be(502);
        _ = response.IsTransient.Should().BeTrue();
    }

    [Fact]
    public async Task EmitirAsync_RateLimited_ReturnsRetryAfter()
    {
        var (client, _) = Build((_, _) =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Content = new StringContent(/*lang=json,strict*/ """{"code":"Request.RateLimited"}""") };
            response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(42));
            return Task.FromResult(response);
        });

        var result = await client.EmitirAsync(SunatRutas.Invoices, "{}", ApiKey, CancellationToken.None);

        _ = result.RetryAfter.Should().Be(TimeSpan.FromSeconds(42));
        _ = result.IsTransient.Should().BeTrue();
    }

    [Fact]
    public async Task EmitirAsync_Timeout_IsAnUnknownOutcome()
    {
        var handler = new RecordingSunatHandler(async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var client = new SunatBillingClient(new HttpClient(handler) { BaseAddress = new Uri("https://billing.test/"), Timeout = TimeSpan.FromMilliseconds(100) });

        var response = await client.EmitirAsync(SunatRutas.Invoices, "{}", ApiKey, CancellationToken.None);

        _ = response.OutcomeUnknown.Should().BeTrue();
        _ = response.IsTransient.Should().BeTrue();
        _ = response.Result.Error.Code.Should().Be("Sunat.Api.Timeout");
    }

    [Fact]
    public async Task EmitirAsync_CallerCancels_Throws()
    {
        var (client, _) = Build(async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        using var source = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        var call = () => client.EmitirAsync(SunatRutas.Invoices, "{}", ApiKey, source.Token);

        _ = await call.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task EmitirAsync_NetworkError_IsAnUnknownOutcome()
    {
        var (client, _) = Build((_, _) => throw new HttpRequestException("refused"));

        var response = await client.EmitirAsync(SunatRutas.Invoices, "{}", ApiKey, CancellationToken.None);

        _ = response.OutcomeUnknown.Should().BeTrue();
        _ = response.Result.Error.Code.Should().Be("Sunat.Api.SinConexion");
        _ = response.Result.StatusCode.Should().Be(503);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData(/*lang=json,strict*/ """{"status":"Accepted"}""")]
    public async Task EmitirAsync_UnreadableSuccess_IsAnUnknownOutcome(string body)
    {
        var (client, _) = Answering(HttpStatusCode.OK, body);

        var response = await client.EmitirAsync(SunatRutas.Invoices, "{}", ApiKey, CancellationToken.None);

        _ = response.OutcomeUnknown.Should().BeTrue();
        _ = response.Result.Error.Code.Should().Be("Sunat.Api.RespuestaInvalida");
    }

    [Theory]
    [InlineData(/*lang=json,strict*/ """{"externalId":"baja-1"}""")]
    [InlineData(/*lang=json,strict*/ """{"externalId":"baja-1","batches":[]}""")]
    [InlineData(/*lang=json,strict*/ """{"externalId":"baja-1","batches":[null]}""")]
    public async Task AnularAsync_AnswerWithoutBatches_IsAnUnknownOutcome(string body)
    {
        var (client, _) = Answering(HttpStatusCode.Accepted, body);

        var response = await client.AnularAsync(new SunatVoidRequest("baja-1", []), ApiKey, CancellationToken.None);

        _ = response.OutcomeUnknown.Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("two words")]
    [InlineData("line\r\nbreak")]
    public async Task EmitirAsync_MalformedApiKey_FailsWithoutCallingOrEchoingIt(string key)
    {
        var (client, handler) = Answering(HttpStatusCode.OK, DocumentJson());

        var response = await client.EmitirAsync(SunatRutas.Invoices, "{}", key, CancellationToken.None);

        _ = response.Result.Error.Code.Should().Be("Sunat.ApiKey.Invalida");
        _ = response.Result.Error.Message.Should().Be("The API key of the company is missing or malformed.");
        _ = handler.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task EmitirAsync_WithoutBaseUrl_AnswersThatTheIntegrationIsOff()
    {
        var handler = new RecordingSunatHandler((_, _) => throw new InvalidOperationException("must not be called"));
        var client = new SunatBillingClient(new HttpClient(handler));

        var response = await client.EmitirAsync(SunatRutas.Invoices, "{}", ApiKey, CancellationToken.None);

        _ = client.Habilitado.Should().BeFalse();
        _ = response.Result.Error.Code.Should().Be("Sunat.Integracion.Desactivada");
        _ = response.Result.StatusCode.Should().Be(503);
        _ = response.OutcomeUnknown.Should().BeFalse();
    }
}
