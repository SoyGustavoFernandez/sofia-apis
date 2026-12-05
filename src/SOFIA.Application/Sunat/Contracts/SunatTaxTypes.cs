using SOFIA.Domain.Enums;

namespace SOFIA.Application.Sunat.Contracts;

// Values of lines[].taxType
public static class SunatTaxTypes
{
    public const string Taxed = "taxed";
    public const string Exempt = "exempt";
    public const string Unaffected = "unaffected";

    public static string From(AfectacionIgv afectacion) => afectacion switch
    {
        AfectacionIgv.Gravado => Taxed,
        AfectacionIgv.Exonerado => Exempt,
        AfectacionIgv.Inafecto => Unaffected,
        _ => throw new ArgumentOutOfRangeException(nameof(afectacion), afectacion, null)
    };
}
