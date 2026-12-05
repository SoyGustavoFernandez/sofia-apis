using SOFIA.Domain.Enums;

namespace SOFIA.Application.Ventas.Common;

// Tax breakdown of a document: IGV only over taxed lines, exempt and unaffected amounts apart, all adding up to the total
public sealed record MontosComprobante(decimal Gravado, decimal Exonerado, decimal Inafecto, decimal Igv)
{
    public static MontosComprobante Desglosar(IEnumerable<(AfectacionIgv Afectacion, decimal Importe)> lineas, decimal total)
    {
        var importes = lineas.ToList();
        var exonerado = Redondear(importes.Where(l => l.Afectacion == AfectacionIgv.Exonerado).Sum(l => l.Importe));
        var inafecto = Redondear(importes.Where(l => l.Afectacion == AfectacionIgv.Inafecto).Sum(l => l.Importe));

        // Rounding of the exempt parts never pushes the taxed part below zero
        var gravadoConIgv = Math.Max(0m, total - exonerado - inafecto);
        var (gravado, igv) = VentaComprobanteGenerator.DesglosarIgv(gravadoConIgv);
        return new(gravado, exonerado, inafecto, igv);
    }

    private static decimal Redondear(decimal valor) => Math.Round(valor, 2, MidpointRounding.AwayFromZero);
}
