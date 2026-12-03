using FluentValidation;

namespace SOFIA.Application.Transferencias.Commands.AceptarTransferencia;

public sealed class AceptarTransferenciaCommandValidator : AbstractValidator<AceptarTransferenciaCommand>
{
    public AceptarTransferenciaCommandValidator()
    {
        _ = RuleFor(command => command.Id).NotEmpty();
        _ = RuleFor(command => command.Lineas).Cascade(CascadeMode.Stop).NotNull()
            .Must(lineas => lineas.TrueForAll(item => item != null) && lineas.Select(item => (item.ProductoId, item.PresentacionId)).Distinct().Count() == lineas.Count);
        _ = RuleForEach(command => command.Lineas).ChildRules(item =>
        {
            _ = item.RuleFor(linea => linea.ProductoId).NotEmpty();
            _ = item.RuleFor(linea => linea.PresentacionId).NotEqual(Guid.Empty);
            _ = item.RuleFor(linea => linea.Cantidad).GreaterThanOrEqualTo(0);
        });
    }
}
