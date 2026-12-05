namespace SOFIA.Application.Sunat.Contracts;

// Body of the credit and debit note routes, customer and currency come from the affected document
public sealed record SunatNoteRequest
{
    public required string ExternalId { get; init; }
    public required string Series { get; init; }
    public required int Number { get; init; }
    public required DateOnly IssueDate { get; init; }
    public TimeOnly? IssueTime { get; init; }
    public required SunatAffectedReference AffectedDocument { get; init; }
    public required string ReasonCode { get; init; }
    public required string Reason { get; init; }
    public required bool PricesIncludeIgv { get; init; }
    public SunatBranch? Branch { get; init; }
    public required IReadOnlyList<SunatLine> Lines { get; init; }
}
