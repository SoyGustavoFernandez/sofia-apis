namespace SOFIA.Application.Sunat.Contracts;

public sealed record SunatTotals(
    decimal TaxableAmount,
    decimal ExemptAmount,
    decimal UnaffectedAmount,
    decimal FreeAmount,
    decimal IgvAmount,
    decimal TotalAmount);
