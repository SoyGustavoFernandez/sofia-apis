using FluentValidation;
using SOFIA.Application.Common.Excel;

namespace SOFIA.Application.Seguros.Commands.CargaMasivaSeguros;

public class CargaMasivaSegurosCommandValidator : AbstractValidator<CargaMasivaSegurosCommand>
{
    public CargaMasivaSegurosCommandValidator()
    {
        _ = RuleFor(v => v.Rows).WithinImportLimits();
        _ = RuleForEach(v => v.Rows).ChildRules(row =>
        {
            _ = row.RuleFor(r => r.NombreComercial).NotEmpty().MaximumLength(150);
            _ = row.RuleFor(r => r.CodigoIdentificadorNacional).NotEmpty().MaximumLength(50);
        });
    }
}
