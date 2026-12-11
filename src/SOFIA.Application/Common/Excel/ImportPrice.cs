using System.Globalization;

namespace SOFIA.Application.Common.Excel;

public enum ImportPriceStatus
{
    Empty,
    Valid,
    Invalid,
    Negative,
}

public static class ImportPrice
{
    // Accepts both decimal comma and decimal point because spreadsheets in Spanish locales produce either
    public static ImportPriceStatus TryParse(string? text, out decimal? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return ImportPriceStatus.Empty;
        }

        var normalized = text.Trim().Replace(',', '.');
        if (!decimal.TryParse(normalized, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var parsed))
        {
            return ImportPriceStatus.Invalid;
        }

        if (parsed < 0)
        {
            return ImportPriceStatus.Negative;
        }

        value = parsed;
        return ImportPriceStatus.Valid;
    }
}
