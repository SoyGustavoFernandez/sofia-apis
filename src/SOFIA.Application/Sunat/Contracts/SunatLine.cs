namespace SOFIA.Application.Sunat.Contracts;

public sealed record SunatLine(string? Code, string Description, string UnitCode, decimal Quantity, decimal UnitPrice, string TaxType);
