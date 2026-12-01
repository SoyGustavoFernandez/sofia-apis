using FluentValidation;

namespace SOFIA.Application.Transferencias.Commands.SolicitarRetorno;

public sealed class SolicitarRetornoCommandValidator : AbstractValidator<SolicitarRetornoCommand>
{
    public SolicitarRetornoCommandValidator() => _ = RuleFor(command => command.Id).NotEmpty();
}
