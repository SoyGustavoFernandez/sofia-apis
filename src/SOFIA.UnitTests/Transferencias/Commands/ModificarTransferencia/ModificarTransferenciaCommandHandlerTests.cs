using FluentAssertions;
using MediatR;
using MockQueryable.Moq;
using Moq;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Transferencias.Commands.ModificarTransferencia;
using SOFIA.Application.Transferencias.Queries.GetDisponibilidadTransferencia;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;

namespace SOFIA.UnitTests.Transferencias.Commands.ModificarTransferencia;

public class ModificarTransferenciaCommandHandlerTests
{
    private readonly Guid _origen = Guid.NewGuid();
    private readonly Guid _destino = Guid.NewGuid();
    private readonly Guid _producto = Guid.NewGuid();
    private readonly Mock<IApplicationDbContext> _db = new();
    private readonly Mock<ICurrentUser> _user = new();
    private readonly Mock<IRequestHandler<GetDisponibilidadTransferenciaQuery, Result<DisponibilidadTransferenciaDto>>> _disponibilidad = new();
    private readonly Transferencia _transferencia;
    private readonly PresentacionVenta _caja;
    private readonly Mock<Microsoft.EntityFrameworkCore.DbSet<LineaSolicitudTransferencia>> _lineas;

    public ModificarTransferenciaCommandHandlerTests()
    {
        _transferencia = Transferencia.Solicitar(_origen, _destino, _destino, Guid.NewGuid(), DateTimeOffset.UtcNow).Value!;
        _caja = PresentacionVenta.Create(_producto, Guid.NewGuid(), "Caja", 2, 1).Value!;
        var anterior = LineaSolicitudTransferencia.Crear(_transferencia.Id, _caja, 1).Value!;
        _lineas = new List<LineaSolicitudTransferencia> { anterior }.BuildMockDbSet();
        _ = _db.SetupGet(ctx => ctx.Transferencias).Returns(new List<Transferencia> { _transferencia }.BuildMockDbSet().Object);
        _ = _db.SetupGet(ctx => ctx.LineasSolicitudTransferencia).Returns(_lineas.Object);
        _ = _db.SetupGet(ctx => ctx.PresentacionesVenta).Returns(new List<PresentacionVenta> { _caja }.BuildMockDbSet().Object);
        _ = _user.SetupGet(actor => actor.IsAuthenticated).Returns(true);
        _ = _user.SetupGet(actor => actor.SucursalId).Returns(_origen.ToString());
    }

    private ModificarTransferenciaCommandHandler Handler(decimal disponible)
    {
        _ = _disponibilidad.Setup(query => query.Handle(It.IsAny<GetDisponibilidadTransferenciaQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success(new DisponibilidadTransferenciaDto(disponible, 1)));
        return new ModificarTransferenciaCommandHandler(_db.Object, _user.Object, _disponibilidad.Object);
    }

    [Fact]
    public async Task Handle_ShouldReturnNotFound_WhenTheTransferBelongsToOtherBranches()
    {
        _ = _user.SetupGet(actor => actor.SucursalId).Returns(Guid.NewGuid().ToString());

        var result = await Handler(10).Handle(new(_transferencia.Id, [new(_producto, _caja.Id, 2)]), CancellationToken.None);

        _ = result.IsFailure.Should().BeTrue();
        _ = result.StatusCode.Should().Be(404);
        _db.Verify(ctx => ctx.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldReplaceTheLinesAndSave_WhenThereIsEnoughStock()
    {
        var result = await Handler(10).Handle(new(_transferencia.Id, [new(_producto, _caja.Id, 2)]), CancellationToken.None);

        _ = result.IsSuccess.Should().BeTrue();
        _lineas.Verify(set => set.Add(It.Is<LineaSolicitudTransferencia>(linea => linea.CantidadSolicitada == 2)), Times.Once);
        _lineas.Verify(set => set.RemoveRange(It.IsAny<IEnumerable<LineaSolicitudTransferencia>>()), Times.Once);
        _db.Verify(ctx => ctx.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_ShouldFailWithoutSaving_WhenTheNewQuantityExceedsTheAvailableStock()
    {
        var result = await Handler(1).Handle(new(_transferencia.Id, [new(_producto, _caja.Id, 5)]), CancellationToken.None);

        _ = result.IsFailure.Should().BeTrue();
        _ = result.Error.Code.Should().Be("Transferencia.StockInsuficiente");
        _db.Verify(ctx => ctx.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldFailWithoutSaving_WhenAPresentationDoesNotExist()
    {
        var result = await Handler(10).Handle(new(_transferencia.Id, [new(_producto, Guid.NewGuid(), 1)]), CancellationToken.None);

        _ = result.IsFailure.Should().BeTrue();
        _ = result.StatusCode.Should().Be(404);
        _db.Verify(ctx => ctx.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }
}
