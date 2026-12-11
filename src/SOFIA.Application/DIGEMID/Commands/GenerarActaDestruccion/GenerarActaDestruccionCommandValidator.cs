using FluentValidation;

namespace SOFIA.Application.DIGEMID.Commands.GenerarActaDestruccion;

public class GenerarActaDestruccionCommandValidator : AbstractValidator<GenerarActaDestruccionCommand>
{
    public GenerarActaDestruccionCommandValidator()
    {
        _ = RuleFor(v => v.NumeroResolucionInterna)
            .NotEmpty().WithMessage("NumeroResolucionInterna is required.")
            .MaximumLength(50).WithMessage("NumeroResolucionInterna must not exceed 50 characters.");

        _ = RuleFor(v => v.EmpresaResiduosBiocontaminados)
            .NotEmpty().WithMessage("EmpresaResiduosBiocontaminados is required.")
            .MaximumLength(150).WithMessage("EmpresaResiduosBiocontaminados must not exceed 150 characters.");

        _ = RuleFor(v => v.ManifiestoTransporteDoc).MaximumLength(50).WithMessage("ManifiestoTransporteDoc must not exceed 50 characters.");
        _ = RuleFor(v => v.FechaEjecucion).NotEmpty().WithMessage("FechaEjecucion is required.");
        _ = RuleFor(v => v.RegenteResponsableId).NotEmpty().WithMessage("RegenteResponsableId is required.");
        _ = RuleFor(v => v.RutaActaFirmadaPdf).MaximumLength(500).WithMessage("RutaActaFirmadaPdf must not exceed 500 characters.");
    }
}
