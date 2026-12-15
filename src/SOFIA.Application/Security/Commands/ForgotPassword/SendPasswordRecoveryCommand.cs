using MediatR;
using SOFIA.Domain.Common;

namespace SOFIA.Application.Security.Commands.ForgotPassword;

// Not an ICommand on purpose: no wrapping transaction, so the link is only sent after the token is saved
public record SendPasswordRecoveryCommand(string Email) : IRequest<Result>;
