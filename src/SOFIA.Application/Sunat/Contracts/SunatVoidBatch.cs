namespace SOFIA.Application.Sunat.Contracts;

// RA or daily summary batch that SUNAT resolves through a ticket
public sealed record SunatVoidBatch
{
    public Guid Id { get; init; }
    public string ExternalId { get; init; } = string.Empty;
    public string? Kind { get; init; }
    public string? Identifier { get; init; }
    public string Status { get; init; } = string.Empty;
    public string? Ticket { get; init; }
    public SunatResult? Sunat { get; init; }
    public SunatMessage? Error { get; init; }
    public IReadOnlyList<Guid>? DocumentIds { get; init; }
}
