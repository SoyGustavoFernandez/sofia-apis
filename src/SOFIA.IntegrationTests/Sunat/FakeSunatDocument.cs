namespace SOFIA.IntegrationTests.Sunat;

// One document as the fake billing API keeps it, owned by the API key that issued it
internal sealed class FakeSunatDocument
{
    public required Guid Id { get; init; }
    public required string ApiKey { get; init; }
    public required string ExternalId { get; init; }
    public required string DocumentType { get; init; }
    public required string Series { get; init; }
    public required int Number { get; init; }
    public required decimal Taxable { get; init; }
    public required decimal Exempt { get; init; }
    public required decimal Unaffected { get; init; }
    public required decimal Igv { get; init; }
    public required string DigestValue { get; init; }
    public string Status { get; set; } = "Accepted";
    public IReadOnlyList<string>? Notes { get; set; }
    public string FullNumber => $"{Series}-{Number}";
    public decimal Total => Taxable + Igv + Exempt + Unaffected;
}
