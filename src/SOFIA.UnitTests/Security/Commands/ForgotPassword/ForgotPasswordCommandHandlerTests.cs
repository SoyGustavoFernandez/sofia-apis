using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Security.Commands.ForgotPassword;

namespace SOFIA.UnitTests.Security.Commands.ForgotPassword;

public class ForgotPasswordCommandHandlerTests
{
    private readonly Mock<IPasswordRecoveryQueue> _queueMock = new();
    private readonly ForgotPasswordCommandHandler _handler;

    public ForgotPasswordCommandHandlerTests() =>
        _handler = new ForgotPasswordCommandHandler(_queueMock.Object, NullLogger<ForgotPasswordCommandHandler>.Instance);

    [Fact]
    public async Task Handle_QueuesTheTrimmedEmailAndSucceeds()
    {
        _ = _queueMock.Setup(q => q.TryEnqueue("ana@farmacia.pe")).Returns(true);

        var result = await _handler.Handle(new ForgotPasswordCommand(" ana@farmacia.pe "), CancellationToken.None);

        _ = result.IsSuccess.Should().BeTrue();
        _queueMock.Verify(q => q.TryEnqueue("ana@farmacia.pe"), Times.Once);
    }

    [Fact]
    public async Task Handle_FullQueue_StillSucceedsSoNothingIsRevealed()
    {
        _ = _queueMock.Setup(q => q.TryEnqueue(It.IsAny<string>())).Returns(false);

        var result = await _handler.Handle(new ForgotPasswordCommand("ana@farmacia.pe"), CancellationToken.None);

        _ = result.IsSuccess.Should().BeTrue();
    }
}
