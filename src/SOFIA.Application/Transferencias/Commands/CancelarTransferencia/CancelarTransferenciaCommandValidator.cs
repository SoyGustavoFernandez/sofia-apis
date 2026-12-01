using FluentValidation;

namespace SOFIA.Application.Transferencias.Commands.CancelarTransferencia;

public sealed class CancelarTransferenciaCommandValidator : AbstractValidator<CancelarTransferenciaCommand>
{
    public CancelarTransferenciaCommandValidator()
    {
        _ = RuleFor(command => command.Id).NotEmpty();
        _ = RuleFor(command => command.Motivo).NotEmpty().MaximumLength(500);
    }
}
