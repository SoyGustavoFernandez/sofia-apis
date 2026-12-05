using FluentValidation;
using SOFIA.Application.Sunat;

namespace SOFIA.Application.Devoluciones.Commands.ProcesarDevolucion;

public class ProcesarDevolucionCommandValidator : AbstractValidator<ProcesarDevolucionCommand>
{
    public ProcesarDevolucionCommandValidator()
    {
        _ = RuleFor(v => v.ComprobanteOrigenId).NotEmpty();
        _ = RuleFor(v => v.MotivoSunatCatalogo).Must(SunatMotivosNotaCredito.EsValido).WithMessage("The reason must be a catalog 09 code accepted with lines: 01, 02, 03, 05, 06, 07, 08, 09 or 10.");
        _ = RuleFor(v => v.SustentoDescriptivo).NotEmpty().MaximumLength(255);
        _ = RuleFor(v => v.MetodoReembolso).IsInEnum();
        _ = RuleFor(v => v.Detalles).NotEmpty();
        _ = RuleForEach(v => v.Detalles).ChildRules(detalles =>
        {
            _ = detalles.RuleFor(d => d.DetalleVentaId).NotEmpty();
            _ = detalles.RuleFor(d => d.CantidadDevuelta).GreaterThan(0);
            _ = detalles.RuleFor(d => d.DestinoFisicoLogico).IsInEnum();
        });
    }
}
