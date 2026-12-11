using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Excel;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Medicamentos.Queries.PreviewImportMedicamentos;

public class PreviewImportMedicamentosQueryHandler(IApplicationDbContext context)
    : IRequestHandler<PreviewImportMedicamentosQuery, PreviewResult>
{
    public async Task<PreviewResult> Handle(PreviewImportMedicamentosQuery request, CancellationToken cancellationToken)
    {
        var imports = new ImportContext(
            [.. await context.Medicamentos
                .Where(m => !m.IsDeleted)
                .Select(m => m.CodigoNacional.ToLower())
                .ToListAsync(cancellationToken)],
            new ImportNameLookup((await context.Laboratorios
                .Select(l => new { l.NombreCompania, l.Id })
                .ToListAsync(cancellationToken)).Select(l => (l.NombreCompania, l.Id))),
            new ImportNameLookup((await context.UnidadesMedida
                .Select(u => new { u.Descripcion, u.Id })
                .ToListAsync(cancellationToken)).Select(u => (u.Descripcion, u.Id))),
            [.. Medicamento.CondicionesValidas.Select(c => c.ToLower())],
            BuildCodeOccurrences(request.Rows));

        return new PreviewResult
        {
            Rows = [.. request.Rows.Select(row => new PreviewRowResult
            {
                RowNumber = row.RowNumber,
                Data = row.Values,
                Errors = ValidateRow(row, imports),
            })],
        };
    }

    private static Dictionary<string, int> BuildCodeOccurrences(List<ExcelRow> rows)
    {
        var occurrences = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows)
        {
            var codigo = row.Values.GetValueOrDefault("CodigoNacional");
            if (!string.IsNullOrWhiteSpace(codigo))
            {
                occurrences[codigo] = occurrences.GetValueOrDefault(codigo) + 1;
            }
        }

        return occurrences;
    }

    private static List<ValidationError> ValidateRow(ExcelRow row, ImportContext ctx)
    {
        var errors = new List<ValidationError>();
        ValidateCodigoNacional(row.Values.GetValueOrDefault("CodigoNacional"), ctx, errors);
        ValidateText(
            row.Values.GetValueOrDefault("NombreComercial"),
            "nombreComercial",
            Medicamento.NombreComercialMaxLength,
            errors);
        ValidateReference(row.Values.GetValueOrDefault("Laboratorio"), "laboratorio", ctx.Laboratorios, errors);
        ValidateReference(row.Values.GetValueOrDefault("UnidadBase"), "unidadBase", ctx.Unidades, errors);
        ValidateCondicionVenta(row.Values.GetValueOrDefault("CondicionVenta"), ctx, errors);
        ValidatePrecioVentaBase(row.Values.GetValueOrDefault("PrecioVentaBase"), errors);
        return errors;
    }

    private static void ValidateCodigoNacional(string? codigo, ImportContext ctx, List<ValidationError> errors)
    {
        if (string.IsNullOrWhiteSpace(codigo))
        {
            errors.Add(new ValidationError("required", "codigoNacional"));
            return;
        }

        if (codigo.Length > Medicamento.CodigoNacionalMaxLength)
        {
            errors.Add(new ValidationError("max-length", "codigoNacional", new() { ["max"] = Medicamento.CodigoNacionalMaxLength }));
        }

        if (ctx.ExistingCodes.Contains(codigo.ToLower()))
        {
            errors.Add(new ValidationError("duplicate", "codigoNacional", new() { ["value"] = codigo }));
        }

        if (ctx.CodeOccurrences.GetValueOrDefault(codigo) > 1)
        {
            errors.Add(new ValidationError("duplicate-in-file", "codigoNacional", new() { ["value"] = codigo }));
        }
    }

    private static void ValidateText(string? value, string field, int maxLength, List<ValidationError> errors)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            errors.Add(new ValidationError("required", field));
        }
        else if (value.Length > maxLength)
        {
            errors.Add(new ValidationError("max-length", field, new() { ["max"] = maxLength }));
        }
    }

    private static void ValidateReference(string? value, string field, ImportNameLookup catalog, List<ValidationError> errors)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            errors.Add(new ValidationError("required", field));
        }
        else if (!catalog.Contains(value))
        {
            errors.Add(new ValidationError("not-found", field, new() { ["value"] = value }));
        }
        else if (catalog.IsAmbiguous(value))
        {
            errors.Add(new ValidationError("ambiguous", field, new() { ["value"] = value }));
        }
    }

    private static void ValidateCondicionVenta(string? value, ImportContext ctx, List<ValidationError> errors)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            errors.Add(new ValidationError("required", "condicionVenta"));
        }
        else if (!ctx.Condiciones.Contains(value.ToLower()))
        {
            errors.Add(new ValidationError("invalid-option", "condicionVenta", new() { ["value"] = value }));
        }
    }

    private static void ValidatePrecioVentaBase(string? value, List<ValidationError> errors)
    {
        switch (ImportPrice.TryParse(value, out _))
        {
            case ImportPriceStatus.Invalid:
                errors.Add(new ValidationError("invalid-decimal", "precioVentaBase"));
                break;
            case ImportPriceStatus.Negative:
                errors.Add(new ValidationError("min-value", "precioVentaBase", new() { ["min"] = 0 }));
                break;
            case ImportPriceStatus.Empty:
                break;
            case ImportPriceStatus.Valid:
                break;
            default:
                break;
        }
    }

    private sealed record ImportContext(
        HashSet<string> ExistingCodes,
        ImportNameLookup Laboratorios,
        ImportNameLookup Unidades,
        HashSet<string> Condiciones,
        Dictionary<string, int> CodeOccurrences);
}
