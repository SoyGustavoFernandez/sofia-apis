using FluentAssertions;
using MockQueryable.Moq;
using Moq;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Delivery.Commands.UpdateDeliveryEstado;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;

namespace SOFIA.UnitTests.Delivery.Commands.UpdateDeliveryEstado;

public class UpdateDeliveryEstadoCommandHandlerTests
{
    private readonly Mock<IApplicationDbContext> _dbContextMock = new();
    private readonly Mock<ISucursalAccess> _sucursalAccessMock = new();
    private readonly Venta _venta = Venta.Create(Guid.NewGuid(), Guid.NewGuid(), null, null, [DetalleVenta.Create(Guid.NewGuid(), 1m, 10m, 8m).Value!]).Value!;
    private readonly List<DespachoDelivery> _despachos = [];
    private readonly UpdateDeliveryEstadoCommandHandler _handler;

    public UpdateDeliveryEstadoCommandHandlerTests()
    {
        _ = _dbContextMock.Setup(c => c.DespachosDelivery).Returns(() => _despachos.BuildMockDbSet().Object);
        _ = _dbContextMock.Setup(c => c.Ventas).Returns(new List<Venta> { _venta }.BuildMockDbSet().Object);
        _ = _dbContextMock.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        _ = _sucursalAccessMock.Setup(s => s.CanAccessAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _handler = new UpdateDeliveryEstadoCommandHandler(_dbContextMock.Object, _sucursalAccessMock.Object);
    }

    private DespachoDelivery AddDespacho()
    {
        var despacho = DespachoDelivery.Create(_venta.Id, "Rappi", null, "Av. Uno 123", null, null).Value!;
        _despachos.Add(despacho);
        return despacho;
    }

    [Fact]
    public async Task Handle_ShouldChangeTheState_WhenTheUserCanAccessTheBranch()
    {
        var despacho = AddDespacho();

        var result = await _handler.Handle(new UpdateDeliveryEstadoCommand(despacho.Id, EstadoDespacho.En_Camino), CancellationToken.None);

        _ = result.IsSuccess.Should().BeTrue();
        _ = despacho.EstadoDespacho.Should().Be(EstadoDespacho.En_Camino);
        _dbContextMock.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_ShouldReturnNotFound_WhenTheDispatchDoesNotExist()
    {
        var result = await _handler.Handle(new UpdateDeliveryEstadoCommand(Guid.NewGuid(), EstadoDespacho.En_Camino), CancellationToken.None);

        _ = result.StatusCode.Should().Be(404);
        _dbContextMock.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldReturnForbidden_WhenTheBranchIsNotAllowed()
    {
        var despacho = AddDespacho();
        _ = _sucursalAccessMock.Setup(s => s.CanAccessAsync(_venta.SucursalId, It.IsAny<CancellationToken>())).ReturnsAsync(false);

        var result = await _handler.Handle(new UpdateDeliveryEstadoCommand(despacho.Id, EstadoDespacho.En_Camino), CancellationToken.None);

        _ = result.Error.Code.Should().Be("Delivery.Despacho.SucursalNoPermitida");
        _ = result.StatusCode.Should().Be(403);
        _ = despacho.EstadoDespacho.Should().Be(EstadoDespacho.Preparando);
        _dbContextMock.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldReturnTheDomainError_WhenTheTransitionIsNotAllowed()
    {
        var despacho = AddDespacho();

        var result = await _handler.Handle(new UpdateDeliveryEstadoCommand(despacho.Id, EstadoDespacho.Entregado), CancellationToken.None);

        _ = result.IsFailure.Should().BeTrue();
        _dbContextMock.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }
}
