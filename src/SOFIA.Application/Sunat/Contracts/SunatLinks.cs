namespace SOFIA.Application.Sunat.Contracts;

// Paths relative to the billing API, they need the API key
public sealed record SunatLinks(string Self, string Xml, string? Cdr, string Pdf);
