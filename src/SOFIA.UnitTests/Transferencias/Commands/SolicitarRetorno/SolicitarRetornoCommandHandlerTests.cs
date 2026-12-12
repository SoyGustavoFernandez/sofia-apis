using FluentAssertions;
using MockQueryable.Moq;
using Moq;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Transferencias.Commands.SolicitarRetorno;
using SOFIA.Domain.Entities;

namespace SOFIA.UnitTests.Transferencias.Commands.SolicitarRetorno;

public class SolicitarRetornoCommandHandlerTests
{
    private readonly Guid _origen = Guid.NewGuid();
    private readonly Guid _destino = Guid.NewGuid();
    private readonly Mock<IApplicationDbContext> _db = new();
    private readonly Mock<ICurrentUser> _user = new();
    private readonly Transferencia _transferencia;

    public SolicitarRetornoCommandHandlerTests()
    {
        _transferencia = Transferencia.Solicitar(_origen, _destino, _destino, Guid.NewGuid(), DateTimeOffset.UtcNow).Value!;
        _ = _db.SetupGet(ctx => ctx.Transferencias).Returns(new List<Transferencia> { _transferencia }.BuildMockDbSet().Object);
        _ = _user.SetupGet(actor => actor.IsAuthenticated).Returns(true);
        _ = _user.SetupGet(actor => actor.Id).Returns(Guid.NewGuid().ToString());
        _ = _user.SetupGet(actor => actor.SucursalId).Returns(_destino.ToString());
    }

    [Fact]
    public async Task Handle_ShouldReturnNotFound_WhenTheCallerIsNotTheDestinationBranch()
    {
        _ = _user.SetupGet(actor => actor.SucursalId).Returns(_origen.ToString());

        var result = await new SolicitarRetornoCommandHandler(_db.Object, _user.Object).Handle(new(_transferencia.Id), CancellationToken.None);

        _ = result.IsFailure.Should().BeTrue();
        _ = result.StatusCode.Should().Be(404);
        _db.Verify(ctx => ctx.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldRejectTheReturn_WhenTheDeliveryIsNotClosedYet()
    {
        var result = await new SolicitarRetornoCommandHandler(_db.Object, _user.Object).Handle(new(_transferencia.Id), CancellationToken.None);

        _ = result.IsFailure.Should().BeTrue();
        _ = result.Error.Code.Should().Be("Transferencia.RetornoInvalido");
        _db.Verify(ctx => ctx.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }
}
