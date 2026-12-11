using SOFIA.Domain.Common;

namespace SOFIA.API.Extensions;

public static class ExportExtensions
{
    // The query already stopped at the limit, so a larger total means the file would be silently truncated
    public static bool ExceedsExportLimit<T>(this PaginatedList<T> page) => page.TotalCount > PaginationLimits.MaxPageSize;

    // Peru has no daylight saving time, so a fixed -5h offset is the local time of every customer
    private static readonly TimeSpan PeruOffset = TimeSpan.FromHours(-5);

    // Timestamps are stored in UTC, so an export must convert them or late-evening rows show the next day
    public static string ToPeruString(this DateTime utc, string format) =>
        new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)).ToOffset(PeruOffset).ToString(format);

    public static string? ToPeruString(this DateTime? utc, string format) => utc?.ToPeruString(format);

    public static string ToPeruString(this DateTimeOffset instant, string format) => instant.ToOffset(PeruOffset).ToString(format);

    public static ObjectResult TooManyRowsResult() => Result.Failure(Error.Validation(
        "Export.TooManyRows",
        $"La exportación supera el máximo de {PaginationLimits.MaxPageSize} filas. Aplica filtros para reducir los resultados."))
        .ToProblemResult();
}
