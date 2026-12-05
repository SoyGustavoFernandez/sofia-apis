namespace SOFIA.Application.Sunat.Contracts;

// The establishment code is 4 digits, 0000 only accepts the fiscal address or none
public sealed record SunatBranch(string Name, string? Address = null, string? EstablishmentCode = null);
