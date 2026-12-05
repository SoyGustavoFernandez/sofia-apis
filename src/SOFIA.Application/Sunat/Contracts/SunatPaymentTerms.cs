namespace SOFIA.Application.Sunat.Contracts;

// SOFIA only sells in cash, so installments are not modelled
public sealed record SunatPaymentTerms(string Type)
{
    public static readonly SunatPaymentTerms Cash = new("cash");
}
