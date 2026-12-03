using FluentAssertions;
using MediatR;
using MockQueryable.Moq;
using Moq;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Transferencias.Commands.AceptarTransferencia;
using SOFIA.Application.Transferencias.Queries.GetDisponibilidadTransferencia;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;

namespace SOFIA.UnitTests.Transferencias.Commands.AceptarTransferencia;

public class AceptarTransferenciaCommandHandlerTests
{
    [Theory]
    [InlineData(2, true)]
    [InlineData(3, false)]
    public async Task Handle_DosPresentacionesDelMismoProducto_NoDuplicaElDisponible(int cajas, bool permitido)
    {
        var origen = Guid.NewGuid();
        var destino = Guid.NewGuid();
        var producto = Guid.NewGuid();
        var cab = Transferencia.Solicitar(origen, destino, destino, Guid.NewGuid(), DateTimeOffset.UtcNow).Value!;
        var unidad = PresentacionVenta.Create(producto, Guid.NewGuid(), "Unidad", 1, 1).Value!;
        var caja = PresentacionVenta.Create(producto, Guid.NewGuid(), "Caja", 2, 1).Value!;
        var primera = LineaSolicitudTransferencia.Crear(cab.Id, unidad, 6).Value!;
        var segunda = LineaSolicitudTransferencia.Crear(cab.Id, caja, 3).Value!;
        var db = new Mock<IApplicationDbContext>();
        _ = db.SetupGet(ctx => ctx.Transferencias).Returns(new List<Transferencia> { cab }.BuildMockDbSet().Object);
        _ = db.SetupGet(ctx => ctx.LineasSolicitudTransferencia).Returns(new List<LineaSolicitudTransferencia> { primera, segunda }.BuildMockDbSet().Object);
        var user = new Mock<ICurrentUser>();
        _ = user.SetupGet(actor => actor.IsAuthenticated).Returns(true);
        _ = user.SetupGet(actor => actor.SucursalId).Returns(origen.ToString());
        var saldo = new Mock<IRequestHandler<GetDisponibilidadTransferenciaQuery, Result<DisponibilidadTransferenciaDto>>>();
        _ = saldo.Setup(query => query.Handle(It.IsAny<GetDisponibilidadTransferenciaQuery>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Success(new DisponibilidadTransferenciaDto(10, 1)));
        var handler = new AceptarTransferenciaCommandHandler(db.Object, user.Object, saldo.Object);
        var resultado = await handler.Handle(new(cab.Id, [new(producto, unidad.Id, 6), new(producto, caja.Id, cajas)]), CancellationToken.None);
        _ = resultado.IsSuccess.Should().Be(permitido);
        db.Verify(ctx => ctx.SaveChangesAsync(It.IsAny<CancellationToken>()), permitido ? Times.Once() : Times.Never());
    }
}
