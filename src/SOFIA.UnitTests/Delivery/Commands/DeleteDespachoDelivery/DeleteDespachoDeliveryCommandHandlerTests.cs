using FluentAssertions;
using MockQueryable.Moq;
using Moq;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Delivery.Commands.DeleteDespachoDelivery;
using SOFIA.Domain.Entities;

namespace SOFIA.UnitTests.Delivery.Commands.DeleteDespachoDelivery;

public class DeleteDespachoDeliveryCommandHandlerTests
{
    private readonly Mock<IApplicationDbContext> _dbContextMock = new();
    private readonly Mock<ISucursalAccess> _sucursalAccessMock = new();
    private readonly Venta _venta = Venta.Create(Guid.NewGuid(), Guid.NewGuid(), null, null, [DetalleVenta.Create(Guid.NewGuid(), 1m, 10m, 8m).Value!]).Value!;
    private readonly List<DespachoDelivery> _despachos = [];
    private readonly Mock<Microsoft.EntityFrameworkCore.DbSet<DespachoDelivery>> _despachosMock;
    private readonly DeleteDespachoDeliveryCommandHandler _handler;

    public DeleteDespachoDeliveryCommandHandlerTests()
    {
        _despachosMock = _despachos.BuildMockDbSet();
        _ = _dbContextMock.Setup(c => c.DespachosDelivery).Returns(_despachosMock.Object);
        _ = _dbContextMock.Setup(c => c.Ventas).Returns(new List<Venta> { _venta }.BuildMockDbSet().Object);
        _ = _dbContextMock.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        _ = _sucursalAccessMock.Setup(s => s.CanAccessAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _handler = new DeleteDespachoDeliveryCommandHandler(_dbContextMock.Object, _sucursalAccessMock.Object);
    }

    private DespachoDelivery AddDespacho()
    {
        var despacho = DespachoDelivery.Create(_venta.Id, "Rappi", null, "Av. Uno 123", null, null).Value!;
        _despachos.Add(despacho);
        return despacho;
    }

    [Fact]
    public async Task Handle_ShouldRemoveAndSave_WhenTheUserCanAccessTheBranch()
    {
        var despacho = AddDespacho();

        var result = await _handler.Handle(new DeleteDespachoDeliveryCommand(despacho.Id), CancellationToken.None);

        _ = result.IsSuccess.Should().BeTrue();
        _despachosMock.Verify(m => m.Remove(despacho), Times.Once);
        _dbContextMock.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_ShouldReturnNotFound_WhenTheDispatchDoesNotExist()
    {
        var result = await _handler.Handle(new DeleteDespachoDeliveryCommand(Guid.NewGuid()), CancellationToken.None);

        _ = result.StatusCode.Should().Be(404);
        _despachosMock.Verify(m => m.Remove(It.IsAny<DespachoDelivery>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldReturnForbidden_WhenTheBranchIsNotAllowed()
    {
        var despacho = AddDespacho();
        _ = _sucursalAccessMock.Setup(s => s.CanAccessAsync(_venta.SucursalId, It.IsAny<CancellationToken>())).ReturnsAsync(false);

        var result = await _handler.Handle(new DeleteDespachoDeliveryCommand(despacho.Id), CancellationToken.None);

        _ = result.Error.Code.Should().Be("Delivery.Despacho.SucursalNoPermitida");
        _ = result.StatusCode.Should().Be(403);
        _despachosMock.Verify(m => m.Remove(It.IsAny<DespachoDelivery>()), Times.Never);
        _dbContextMock.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }
}
