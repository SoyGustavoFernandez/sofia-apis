using MediatR;
using Microsoft.Extensions.Logging;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Domain.Common;

namespace SOFIA.Application.Security.Commands.ForgotPassword;

public class ForgotPasswordCommandHandler(IPasswordRecoveryQueue queue, ILogger<ForgotPasswordCommandHandler> logger) : IRequestHandler<ForgotPasswordCommand, Result>
{
    public Task<Result> Handle(ForgotPasswordCommand request, CancellationToken cancellationToken)
    {
        if (!queue.TryEnqueue(request.Email.Trim()))
        {
            logger.LogWarning("Password recovery queue is full; a request was dropped.");
        }

        // Always succeed — never reveal whether the account exists (prevents user enumeration).
        return Task.FromResult(Result.Success());
    }
}
