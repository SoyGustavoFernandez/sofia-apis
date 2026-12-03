using FluentValidation;

namespace SOFIA.Application.Transferencias.Commands.SolicitarTransferencia;

public sealed class SolicitarTransferenciaCommandValidator : AbstractValidator<SolicitarTransferenciaCommand>
{
    public SolicitarTransferenciaCommandValidator()
    {
        _ = RuleFor(command => command.ContraparteId).NotEmpty();
        _ = RuleFor(command => command.Lineas).Cascade(CascadeMode.Stop).NotEmpty()
            .Must(lineas => lineas.All(item => item != null) && lineas.Select(item => (item.ProductoId, item.PresentacionId)).Distinct().Count() == lineas.Count && lineas.Any(item => item.Cantidad > 0));
        _ = RuleForEach(command => command.Lineas).ChildRules(item =>
        {
            _ = item.RuleFor(linea => linea.ProductoId).NotEmpty();
            _ = item.RuleFor(linea => linea.PresentacionId).NotEqual(Guid.Empty);
            _ = item.RuleFor(linea => linea.Cantidad).GreaterThan(0);
        });
    }
}
