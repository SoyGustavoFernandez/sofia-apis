using FluentValidation;
using SOFIA.Domain.Enums;

namespace SOFIA.Application.DIGEMID.Commands.ResolverCuarentena;

public class ResolverCuarentenaCommandValidator : AbstractValidator<ResolverCuarentenaCommand>
{
    public const int MaxRegistros = 100;

    public ResolverCuarentenaCommandValidator()
    {
        _ = RuleFor(x => x.RegistroIds)
            .NotEmpty()
            .Must(ids => ids.Count <= MaxRegistros && ids.Distinct().Count() == ids.Count)
            .WithMessage($"RegistroIds must hold up to {MaxRegistros} different records.");
        _ = RuleFor(x => x.Resolucion)
            .Must(r => EstadoResolucionCuarentena.EsValido(r) && r != EstadoResolucionCuarentena.Retenido)
            .WithMessage("Resolucion must be one of: Liberado, Destruido, Devuelto.");

        _ = When(x => x.Resolucion == EstadoResolucionCuarentena.Destruido, () =>
        {
            _ = RuleFor(x => x.Acta).NotNull().WithMessage("A destruction needs its record data.");
            _ = When(x => x.Acta is not null, () =>
            {
                _ = RuleFor(x => x.Acta!.NumeroResolucionInterna).NotEmpty().MaximumLength(50);
                _ = RuleFor(x => x.Acta!.EmpresaResiduosBiocontaminados).NotEmpty().MaximumLength(150);
                _ = RuleFor(x => x.Acta!.ManifiestoTransporteDoc).MaximumLength(50);
                _ = RuleFor(x => x.Acta!.FechaEjecucion).NotEmpty();
                _ = RuleFor(x => x.Acta!.RegenteResponsableId).NotEmpty();
            });
        });
    }
}
