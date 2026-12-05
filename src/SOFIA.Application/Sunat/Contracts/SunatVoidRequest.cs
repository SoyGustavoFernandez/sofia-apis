namespace SOFIA.Application.Sunat.Contracts;

// Body of the voided route
public sealed record SunatVoidRequest(string ExternalId, IReadOnlyList<SunatVoidItem> Documents);
