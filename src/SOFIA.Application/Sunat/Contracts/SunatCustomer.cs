namespace SOFIA.Application.Sunat.Contracts;

public sealed record SunatCustomer(string DocumentType, string DocumentNumber, string Name, string? Address = null);
