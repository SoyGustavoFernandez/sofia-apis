namespace SOFIA.Application.Sunat.Contracts;

// Answer of the issue routes and of the document query
public sealed record SunatDocumentResponse
{
    public Guid Id { get; init; }
    public string ExternalId { get; init; } = string.Empty;
    public string DocumentType { get; init; } = string.Empty;
    public string Series { get; init; } = string.Empty;
    public int Number { get; init; }
    public string FullNumber { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public SunatTotals? Totals { get; init; }
    public string? DigestValue { get; init; }
    public string? QrContent { get; init; }
    public SunatResult? Sunat { get; init; }
    public SunatMessage? Error { get; init; }
    public SunatLinks? Links { get; init; }

    // Advice of the API sent only by the issue routes, unrelated to the SUNAT notes
    public IReadOnlyList<SunatMessage>? Warnings { get; init; }
}
