namespace SOFIA.Application.Sunat.Contracts;

// Values of "status" in a void batch answer
public static class SunatVoidStatus
{
    public const string Pending = "Pending";
    public const string Sending = "Sending";
    public const string AwaitingTicket = "AwaitingTicket";
    public const string Accepted = "Accepted";
    public const string Rejected = "Rejected";
    public const string Error = "Error";
    public const string NeedsReview = "NeedsReview";
}
