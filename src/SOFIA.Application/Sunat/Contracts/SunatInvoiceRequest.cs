namespace SOFIA.Application.Sunat.Contracts;

// Body of the invoices route (01 and 03)
public sealed record SunatInvoiceRequest
{
    public required string ExternalId { get; init; }
    public required string DocumentType { get; init; }
    public required string Series { get; init; }
    public required int Number { get; init; }
    public required DateOnly IssueDate { get; init; }
    public TimeOnly? IssueTime { get; init; }
    public required string Currency { get; init; }
    public required bool PricesIncludeIgv { get; init; }
    public SunatCustomer? Customer { get; init; }
    public SunatPaymentTerms? PaymentTerms { get; init; }
    public SunatBranch? Branch { get; init; }
    public required IReadOnlyList<SunatLine> Lines { get; init; }
}
