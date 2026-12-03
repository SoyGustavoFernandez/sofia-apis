using FluentValidation;

namespace SOFIA.Application.Transferencias.Commands.ModificarTransferencia;

public sealed class ModificarTransferenciaCommandValidator : AbstractValidator<ModificarTransferenciaCommand>
{
    public ModificarTransferenciaCommandValidator()
    {
        _ = RuleFor(command => command.Id).NotEmpty();
        _ = RuleFor(command => command.Lineas).Cascade(CascadeMode.Stop).NotEmpty()
            .Must(lineas => lineas.TrueForAll(item => item != null) && lineas.Select(item => (item.ProductoId, item.PresentacionId)).Distinct().Count() == lineas.Count && lineas.Exists(item => item.Cantidad > 0));
        _ = RuleForEach(command => command.Lineas).ChildRules(item =>
        {
            _ = item.RuleFor(linea => linea.ProductoId).NotEmpty();
            _ = item.RuleFor(linea => linea.PresentacionId).NotEqual(Guid.Empty);
            _ = item.RuleFor(linea => linea.Cantidad).GreaterThanOrEqualTo(0);
        });
    }
}
