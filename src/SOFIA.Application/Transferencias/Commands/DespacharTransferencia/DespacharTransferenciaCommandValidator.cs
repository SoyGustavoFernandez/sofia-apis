using FluentValidation;

namespace SOFIA.Application.Transferencias.Commands.DespacharTransferencia;

public sealed class DespacharTransferenciaCommandValidator : AbstractValidator<DespacharTransferenciaCommand>
{
    public DespacharTransferenciaCommandValidator() => _ = RuleFor(command => command.Id).NotEmpty();
}
