namespace SOFIA.Application.Sunat.Contracts;

// Answer of the voided route
public sealed record SunatVoidResponse
{
    public string ExternalId { get; init; } = string.Empty;
    public IReadOnlyList<SunatVoidBatch>? Batches { get; init; }
}
