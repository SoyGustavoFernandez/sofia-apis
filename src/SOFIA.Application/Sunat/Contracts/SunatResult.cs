namespace SOFIA.Application.Sunat.Contracts;

// CDR answer of SUNAT, notes mean the document was accepted with observations
public sealed record SunatResult(string? ResponseCode, string? Description, IReadOnlyList<string>? Notes = null);
