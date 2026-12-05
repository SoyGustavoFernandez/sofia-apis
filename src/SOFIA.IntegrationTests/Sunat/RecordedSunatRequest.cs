namespace SOFIA.IntegrationTests.Sunat;

internal sealed record RecordedSunatRequest(
    HttpMethod Method, Uri Uri, string? ApiKey, string[] HeaderNames, string? ContentType, byte[]? Body);
