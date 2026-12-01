using System.Reflection;
using FluentAssertions;
using MockQueryable.Moq;
using Moq;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Transferencias.Queries.GetDisponibilidadTransferencia;
using SOFIA.Domain.Entities;

namespace SOFIA.UnitTests.Transferencias.Queries;

public class GetDisponibilidadTransferenciaTests
{
    [Theory]
    [InlineData(0, 4)]
    [InlineData(-25, 10)]
    public async Task Handle_ReservaDeOtraPresentacion_DescuentaSoloMientrasEsteActiva(int horas, int esperado)
    {
        var origen = Sucursal.Create("Origen", "Direccion", "LIC-001").Value!;
        var destino = Guid.NewGuid();
        var producto = Guid.NewGuid();
        var unidad = PresentacionVenta.Create(producto, Guid.NewGuid(), "Unidad", 1, 1).Value!;
        var caja = PresentacionVenta.Create(producto, Guid.NewGuid(), "Caja", 2, 1).Value!;
        var lote = LoteInventario.Create(producto, "L1", null, DateTimeOffset.UtcNow.AddYears(1)).Value!;
        var inventario = InventarioSucursal.Create(origen.Id, lote.Id, 10).Value!;
        typeof(InventarioSucursal).GetField("<Lote>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(inventario, lote);
        var cabecera = Transferencia.Create(origen.Id, destino, Guid.NewGuid(), [DetalleTransferencia.Create(lote.Id, 6).Value!]).Value!;
        var linea = LineaSolicitudTransferencia.Crear(cabecera.Id, caja, 3).Value!;
        _ = linea.Reservar(3, 10, DateTimeOffset.UtcNow.AddHours(horas)).IsSuccess.Should().BeTrue();
        var db = new Mock<IApplicationDbContext>();
        _ = db.SetupGet(ctx => ctx.Sucursales).Returns(new List<Sucursal> { origen }.BuildMockDbSet().Object);
        _ = db.SetupGet(ctx => ctx.PresentacionesVenta).Returns(new List<PresentacionVenta> { unidad, caja }.BuildMockDbSet().Object);
        _ = db.SetupGet(ctx => ctx.Transferencias).Returns(new List<Transferencia> { cabecera }.BuildMockDbSet().Object);
        _ = db.SetupGet(ctx => ctx.LineasSolicitudTransferencia).Returns(new List<LineaSolicitudTransferencia> { linea }.BuildMockDbSet().Object);
        _ = db.SetupGet(ctx => ctx.LotesEnSucursal).Returns(new List<InventarioSucursal> { inventario }.BuildMockDbSet().Object);
        _ = db.SetupGet(ctx => ctx.DigemidInventarioCuarentena).Returns(new List<DigemidInventarioCuarentena>().BuildMockDbSet().Object);
        var user = new Mock<ICurrentUser>();
        _ = user.SetupGet(usuario => usuario.IsAuthenticated).Returns(true);
        _ = user.SetupGet(usuario => usuario.SucursalId).Returns(destino.ToString());

        var respuesta = await new GetDisponibilidadTransferenciaQueryHandler(db.Object, user.Object)
            .Handle(new GetDisponibilidadTransferenciaQuery(origen.Id, unidad.Id), CancellationToken.None);

        _ = respuesta.Value!.DisponibleBase.Should().Be(esperado);
        _ = inventario.CantidadFisica.Should().Be(10);
        db.Verify(ctx => ctx.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }
}
