namespace SOFIA.IntegrationTests.Sunat;

// Keeps a copy of every request and answers with the scripted response
internal sealed class RecordingSunatHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
{
    public List<RecordedSunatRequest> Requests { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(new RecordedSunatRequest(
            request.Method,
            request.RequestUri!,
            request.Headers.TryGetValues("X-Api-Key", out var values) ? values.Single() : null,
            [.. request.Headers.Select(h => h.Key)],
            request.Content?.Headers.ContentType?.ToString(),
            request.Content is null ? null : await request.Content.ReadAsByteArrayAsync(cancellationToken)));
        return await respond(request, cancellationToken);
    }
}
