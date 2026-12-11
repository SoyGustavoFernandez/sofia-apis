using FluentAssertions;
using MockQueryable.Moq;
using Moq;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Inventarios.Commands.DeleteLote;
using SOFIA.Domain.Entities;

namespace SOFIA.UnitTests.Inventarios.Commands.DeleteLote;

public class DeleteLoteInventarioCommandHandlerTests
{
    private static readonly DateTimeOffset FutureDate = DateTimeOffset.UtcNow.AddYears(1);

    private readonly Mock<IApplicationDbContext> _dbContextMock = new();
    private Mock<Microsoft.EntityFrameworkCore.DbSet<LoteInventario>> _lotesMock = new List<LoteInventario>().BuildMockDbSet();
    private Mock<Microsoft.EntityFrameworkCore.DbSet<InventarioSucursal>> _stockMock = new List<InventarioSucursal>().BuildMockDbSet();
    private Mock<Microsoft.EntityFrameworkCore.DbSet<DetalleVenta>> _ventasMock = new List<DetalleVenta>().BuildMockDbSet();
    private Mock<Microsoft.EntityFrameworkCore.DbSet<DetalleTransferencia>> _transferenciasMock = new List<DetalleTransferencia>().BuildMockDbSet();
    private Mock<Microsoft.EntityFrameworkCore.DbSet<DigemidInventarioCuarentena>> _cuarentenaMock = new List<DigemidInventarioCuarentena>().BuildMockDbSet();
    private readonly Mock<Microsoft.EntityFrameworkCore.DbSet<ServicioClinicoInmunizacion>> _inmunizacionesMock = new List<ServicioClinicoInmunizacion>().BuildMockDbSet();
    private Mock<Microsoft.EntityFrameworkCore.DbSet<MagistralConsumoInsumo>> _consumosMock = new List<MagistralConsumoInsumo>().BuildMockDbSet();
    private Mock<Microsoft.EntityFrameworkCore.DbSet<MagistralOrdenProduccion>> _ordenesMock = new List<MagistralOrdenProduccion>().BuildMockDbSet();
    private readonly Mock<Microsoft.EntityFrameworkCore.DbSet<CitaServicio>> _citasMock = new List<CitaServicio>().BuildMockDbSet();
    private readonly DeleteLoteInventarioHandler _handler;

    public DeleteLoteInventarioCommandHandlerTests()
    {
        _ = _dbContextMock.Setup(c => c.LotesInventario).Returns(() => _lotesMock.Object);
        _ = _dbContextMock.Setup(c => c.LotesEnSucursal).Returns(() => _stockMock.Object);
        _ = _dbContextMock.Setup(c => c.DetallesVenta).Returns(() => _ventasMock.Object);
        _ = _dbContextMock.Setup(c => c.DetallesTransferencia).Returns(() => _transferenciasMock.Object);
        _ = _dbContextMock.Setup(c => c.DigemidInventarioCuarentena).Returns(() => _cuarentenaMock.Object);
        _ = _dbContextMock.Setup(c => c.ServiciosClinicosInmunizacion).Returns(() => _inmunizacionesMock.Object);
        _ = _dbContextMock.Setup(c => c.MagistralesConsumosInsumo).Returns(() => _consumosMock.Object);
        _ = _dbContextMock.Setup(c => c.MagistralesOrdenesProduccion).Returns(() => _ordenesMock.Object);
        _ = _dbContextMock.Setup(c => c.CitasServicio).Returns(() => _citasMock.Object);
        _ = _dbContextMock.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        _handler = new DeleteLoteInventarioHandler(_dbContextMock.Object);
    }

    private static LoteInventario NewLote() =>
        LoteInventario.Create(Guid.NewGuid(), "LOT-001", null, FutureDate).Value!;

    [Fact]
    public async Task Handle_ShouldReturnNotFound_WhenLoteDoesNotExist()
    {
        var result = await _handler.Handle(new DeleteLoteInventarioCommand(Guid.NewGuid()), CancellationToken.None);

        _ = result.IsFailure.Should().BeTrue();
        _ = result.Error.Code.Should().Be("LoteInventario.NotFound");
        _ = result.StatusCode.Should().Be(404);
    }

    [Fact]
    public async Task Handle_ShouldReturnConflict_WhenLoteHasStock()
    {
        var lote = NewLote();
        _lotesMock = new List<LoteInventario> { lote }.BuildMockDbSet();
        _stockMock = new List<InventarioSucursal>
        {
            InventarioSucursal.Create(Guid.NewGuid(), lote.Id, 10).Value!,
        }.BuildMockDbSet();

        var result = await _handler.Handle(new DeleteLoteInventarioCommand(lote.Id), CancellationToken.None);

        _ = result.IsFailure.Should().BeTrue();
        _ = result.Error.Code.Should().Be("LoteInventario.InUse");
        _ = result.StatusCode.Should().Be(409);
        _lotesMock.Verify(m => m.Remove(It.IsAny<LoteInventario>()), Times.Never);
        _dbContextMock.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldReturnConflict_WhenLoteHasSales()
    {
        var lote = NewLote();
        _lotesMock = new List<LoteInventario> { lote }.BuildMockDbSet();
        _ventasMock = new List<DetalleVenta>
        {
            DetalleVenta.Create(lote.Id, 1, 5, 3).Value!,
        }.BuildMockDbSet();

        var result = await _handler.Handle(new DeleteLoteInventarioCommand(lote.Id), CancellationToken.None);

        _ = result.IsFailure.Should().BeTrue();
        _ = result.Error.Code.Should().Be("LoteInventario.InUse");
        _ = result.StatusCode.Should().Be(409);
    }

    [Fact]
    public async Task Handle_ShouldReturnConflict_WhenLoteWasTransferred()
    {
        var lote = NewLote();
        _lotesMock = new List<LoteInventario> { lote }.BuildMockDbSet();
        _transferenciasMock = new List<DetalleTransferencia> { DetalleTransferencia.Create(lote.Id, 5).Value! }.BuildMockDbSet();

        var result = await _handler.Handle(new DeleteLoteInventarioCommand(lote.Id), CancellationToken.None);

        _ = result.Error.Code.Should().Be("LoteInventario.InUse");
        _ = result.StatusCode.Should().Be(409);
    }

    [Fact]
    public async Task Handle_ShouldReturnConflict_WhenLoteIsInQuarantine()
    {
        var lote = NewLote();
        _lotesMock = new List<LoteInventario> { lote }.BuildMockDbSet();
        _cuarentenaMock = new List<DigemidInventarioCuarentena>
        {
            DigemidInventarioCuarentena.Create(Guid.NewGuid(), lote.Id, null, 2, "Vencido", "Retenido", Guid.NewGuid()).Value!,
        }.BuildMockDbSet();

        var result = await _handler.Handle(new DeleteLoteInventarioCommand(lote.Id), CancellationToken.None);

        _ = result.Error.Code.Should().Be("LoteInventario.InUse");
    }

    [Fact]
    public async Task Handle_ShouldReturnConflict_WhenLoteWasUsedAsCompoundingInput()
    {
        var lote = NewLote();
        _lotesMock = new List<LoteInventario> { lote }.BuildMockDbSet();
        _consumosMock = new List<MagistralConsumoInsumo>
        {
            MagistralConsumoInsumo.Create(Guid.NewGuid(), lote.Id, 1, "g").Value!,
        }.BuildMockDbSet();

        var result = await _handler.Handle(new DeleteLoteInventarioCommand(lote.Id), CancellationToken.None);

        _ = result.Error.Code.Should().Be("LoteInventario.InUse");
    }

    [Fact]
    public async Task Handle_ShouldReturnConflict_WhenLoteWasGeneratedByACompoundingOrder()
    {
        var lote = NewLote();
        _lotesMock = new List<LoteInventario> { lote }.BuildMockDbSet();
        _ordenesMock = new List<MagistralOrdenProduccion>
        {
            MagistralOrdenProduccion.Create(Guid.NewGuid(), null, Guid.NewGuid(), lote.Id, 1, Guid.NewGuid(), "Iniciada").Value!,
        }.BuildMockDbSet();

        var result = await _handler.Handle(new DeleteLoteInventarioCommand(lote.Id), CancellationToken.None);

        _ = result.Error.Code.Should().Be("LoteInventario.InUse");
    }

    [Fact]
    public async Task Handle_ShouldRemoveAndSave_WhenLoteHasNoStockOrSales()
    {
        var lote = NewLote();
        _lotesMock = new List<LoteInventario> { lote }.BuildMockDbSet();

        var result = await _handler.Handle(new DeleteLoteInventarioCommand(lote.Id), CancellationToken.None);

        _ = result.IsSuccess.Should().BeTrue();
        _lotesMock.Verify(m => m.Remove(lote), Times.Once);
        _dbContextMock.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }
}
