using SOFIA.Domain.Common;

namespace SOFIA.Application.Sunat.Contracts;

// Outcome of one call: the repo Result plus what the delivery worker needs to decide on a retry
public sealed class SunatApiResponse<T>
    where T : class
{
    private SunatApiResponse(int status, Result<T> result, TimeSpan? retryAfter, IReadOnlyList<string>? validationErrors)
    {
        Status = status;
        Result = result;
        RetryAfter = retryAfter;
        ValidationErrors = validationErrors ?? [];
    }

    // HTTP status of the billing API (or its local equivalent), 0 when the outcome is unknown
    public int Status { get; }

    // The error code is the ProblemDetails code and the status code is safe to answer to SOFIA clients
    public Result<T> Result { get; }
    public TimeSpan? RetryAfter { get; }

    // "field: code" pairs of a Request.Validation answer
    public IReadOnlyList<string> ValidationErrors { get; }

    public bool IsSuccess => Result.IsSuccess;
    public T? Value => Result.IsSuccess ? Result.Value : null;

    // The request may or may not have been processed, only repeating the same one is safe
    public bool OutcomeUnknown => Status == 0;

    // Can succeed later without changing the request, tax validation errors never do
    public bool IsTransient => !IsSuccess
        && (Status is 0 or 401 or 403 or 408 or 429 or >= 500 || Result.Error.Code is "Concurrency.Conflict" or "Document.Affected.NotAccepted"
            or "Document.Affected.NotFound" or "Tenant.Certificate.Unusable");

    // A credit note sent before its boleta or factura was accepted, it only succeeds if that document still can be
    public bool EsperaDocumentoAfectado => !IsSuccess && Result.Error.Code is "Document.Affected.NotAccepted" or "Document.Affected.NotFound";

    public static SunatApiResponse<T> Success(int status, T value) =>
        new(status, Domain.Common.Result.Success(value), null, null);

    public static SunatApiResponse<T> Failure(
        int status, string code, string message, TimeSpan? retryAfter = null, IReadOnlyList<string>? validationErrors = null) =>
        new(status, Domain.Common.Result.Failure<T>(ToError(status, code, message), ToCallerStatus(status)), retryAfter, validationErrors);

    public static SunatApiResponse<T> Unknown(string code, string message) => Failure(0, code, message);

    // Credential problems with the billing API must never look like a SOFIA 401 or 403
    private static int ToCallerStatus(int status) => status switch
    {
        400 or 404 or 409 or 413 or 422 => status,
        0 or 503 => 503,
        _ => 502
    };

    private static Error ToError(int status, string code, string message) => status switch
    {
        400 or 413 or 422 => Error.Validation(code, message),
        404 => Error.NotFound(code, message),
        409 => Error.Conflict(code, message),
        _ => Error.Failure(code, message)
    };
}
