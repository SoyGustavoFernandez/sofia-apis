using FluentAssertions;
using MockQueryable.Moq;
using Moq;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Proveedores.Commands.ActualizarPrecioProveedor;
using SOFIA.Domain.Entities;

namespace SOFIA.UnitTests.Proveedores.Commands.ActualizarPrecioProveedor;

public class ActualizarPrecioProveedorCommandHandlerTests
{
    private readonly Mock<IApplicationDbContext> _context = new();

    private ActualizarPrecioProveedorCommandHandler Handler(params HistorialPrecioProveedor[] precios)
    {
        _ = _context.Setup(c => c.HistorialPreciosProveedor).Returns(precios.ToList().BuildMockDbSet().Object);
        return new ActualizarPrecioProveedorCommandHandler(_context.Object);
    }

    private static HistorialPrecioProveedor Precio(DateTime? fin = null) =>
        HistorialPrecioProveedor.Create(Guid.NewGuid(), Guid.NewGuid(), 10m, DateTime.UtcNow.AddDays(-5), fin, 2, 1).Value;

    [Fact]
    public async Task Handle_CurrentPrice_UpdatesCostLeadTimeAndMinimum()
    {
        var precio = Precio();

        var result = await Handler(precio).Handle(new ActualizarPrecioProveedorCommand(precio.Id, 8.123456m, 7, 12), default);

        _ = result.IsSuccess.Should().BeTrue();
        _ = precio.CostoPorUnidadBase.Should().Be(8.1235m);
        _ = precio.LeadTimeDias.Should().Be(7);
        _ = precio.CantidadMinCompra.Should().Be(12);
        _context.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_ClosedPrice_Returns409()
    {
        var precio = Precio(DateTime.UtcNow.AddDays(-1));

        var result = await Handler(precio).Handle(new ActualizarPrecioProveedorCommand(precio.Id, 8m, 1, 1), default);

        _ = result.Error.Code.Should().Be("PrecioProveedor.Cerrado");
        _ = precio.CostoPorUnidadBase.Should().Be(10m);
    }

    [Fact]
    public async Task Handle_UnknownPrice_Returns404()
    {
        var result = await Handler().Handle(new ActualizarPrecioProveedorCommand(Guid.NewGuid(), 8m, 1, 1), default);

        _ = result.Error.Code.Should().Be("PrecioProveedor.NotFound");
    }
}
