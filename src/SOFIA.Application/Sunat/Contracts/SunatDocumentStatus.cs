namespace SOFIA.Application.Sunat.Contracts;

// Values of "status" in a document answer
public static class SunatDocumentStatus
{
    public const string Pending = "Pending";
    public const string Sending = "Sending";
    public const string Accepted = "Accepted";
    public const string Rejected = "Rejected";
    public const string Error = "Error";
    public const string NeedsReview = "NeedsReview";
    public const string Voiding = "Voiding";
    public const string Voided = "Voided";
}
