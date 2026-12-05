namespace SOFIA.Application.Sunat.Contracts;

// Relative issue routes, one of them is stored with every payload
public static class SunatRutas
{
    public const string Invoices = "api/v1/documents/invoices";
    public const string CreditNotes = "api/v1/documents/credit-notes";
    public const string DebitNotes = "api/v1/documents/debit-notes";

    public static bool EsDeEmision(string? ruta) => ruta is Invoices or CreditNotes or DebitNotes;
}
