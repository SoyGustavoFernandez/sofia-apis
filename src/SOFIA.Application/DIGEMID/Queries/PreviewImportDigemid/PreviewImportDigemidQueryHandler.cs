using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Excel;
using SOFIA.Application.Common.Interfaces;

namespace SOFIA.Application.DIGEMID.Queries.PreviewImportDigemid;

public class PreviewImportDigemidQueryHandler(IApplicationDbContext context)
    : IRequestHandler<PreviewImportDigemidQuery, PreviewResult>
{
    public async Task<PreviewResult> Handle(PreviewImportDigemidQuery request, CancellationToken cancellationToken)
    {
        var existingCodes = await context.DigemidCatalogoProductos
            .Select(d => d.CodProd.ToLower())
            .ToListAsync(cancellationToken);
        var existingSet = new HashSet<string>(existingCodes);

        var seenCodes = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in request.Rows)
        {
            var cod = row.Values.GetValueOrDefault("CodProd");
            if (!string.IsNullOrWhiteSpace(cod))
            {
                if (!seenCodes.ContainsKey(cod))
                {
                    seenCodes[cod] = [];
                }

                seenCodes[cod].Add(row.RowNumber);
            }
        }

        return new PreviewResult
        {
            Rows = [.. request.Rows.Select(row =>
            {
                var errors = new List<ValidationError>();
                var cod = row.Values.GetValueOrDefault("CodProd");
                var nom = row.Values.GetValueOrDefault("NomProd");
                var estado = row.Values.GetValueOrDefault("Estado");

                if (string.IsNullOrWhiteSpace(cod))
                {
                    errors.Add(new ValidationError("required", "codProd"));
                }
                else
                {
                    if (existingSet.Contains(cod.ToLower())) { errors.Add(new ValidationError("duplicate", "codProd", new() { ["value"] = cod })); } if (seenCodes.TryGetValue(cod, out var rowsWithSame) && rowsWithSame.Count > 1) { errors.Add(new ValidationError("duplicate-in-file", "codProd", new() { ["value"] = cod })); } }

                if (string.IsNullOrWhiteSpace(nom)) { errors.Add(new ValidationError("required", "nomProd")); } if (string.IsNullOrWhiteSpace(estado)) { errors.Add(new ValidationError("required", "estado")); } AddMaxLengthErrors(row, errors); return new PreviewRowResult { RowNumber = row.RowNumber, Data = row.Values, Errors = errors };
            })]
        };
    }

    // Same limits as the database columns, otherwise the whole file fails when saved
    private static readonly (string Column, string Field, int Max)[] MaxLengths =
    [
        ("CodProd", "codProd", 20),
        ("NomProd", "nomProd", 255),
        ("Concent", "concent", 255),
        ("FormaFarmaceutica", "formaFarmaceutica", 150),
        ("Fraccion", "fraccion", 100),
        ("RegistroSanitario", "registroSanitario", 50),
        ("Titular", "titular", 255),
    ];

    private static void AddMaxLengthErrors(ExcelRow row, List<ValidationError> errors)
    {
        foreach (var (column, field, max) in MaxLengths)
        {
            var value = row.Values.GetValueOrDefault(column);
            if (value is not null && value.Length > max)
            {
                errors.Add(new ValidationError("max-length", field, new() { ["max"] = max }));
            }
        }
    }
}
