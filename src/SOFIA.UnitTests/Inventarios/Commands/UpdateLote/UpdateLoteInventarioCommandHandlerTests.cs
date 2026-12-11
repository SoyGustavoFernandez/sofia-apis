using FluentAssertions;
using MockQueryable.Moq;
using Moq;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Inventarios.Commands.UpdateLote;
using SOFIA.Domain.Entities;

namespace SOFIA.UnitTests.Inventarios.Commands.UpdateLote;

public class UpdateLoteInventarioCommandHandlerTests
{
    private static readonly DateTimeOffset FutureDate = DateTimeOffset.UtcNow.AddYears(1);

    private readonly Mock<IApplicationDbContext> _dbContextMock = new();
    private readonly Guid _productoId = Guid.NewGuid();
    private readonly List<LoteInventario> _lotes = [];
    private readonly Mock<Microsoft.EntityFrameworkCore.DbSet<LoteInventario>> _lotesMock;
    private readonly UpdateLoteInventarioHandler _handler;

    public UpdateLoteInventarioCommandHandlerTests()
    {
        _lotesMock = _lotes.BuildMockDbSet();
        _ = _dbContextMock.Setup(c => c.LotesInventario).Returns(_lotesMock.Object);
        _ = _dbContextMock.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        _handler = new UpdateLoteInventarioHandler(_dbContextMock.Object);
    }

    private LoteInventario AddLote(string numero)
    {
        var lote = LoteInventario.Create(_productoId, numero, null, FutureDate).Value!;
        _lotes.Add(lote);
        _ = _lotesMock.Setup(m => m.FindAsync(It.Is<object[]>(k => (Guid)k[0] == lote.Id), It.IsAny<CancellationToken>()))
            .Returns(ValueTask.FromResult<LoteInventario?>(lote));
        return lote;
    }

    [Fact]
    public async Task Handle_ShouldReturnNotFound_WhenTheBatchDoesNotExist()
    {
        _ = _lotesMock.Setup(m => m.FindAsync(It.IsAny<object[]>(), It.IsAny<CancellationToken>()))
            .Returns(ValueTask.FromResult<LoteInventario?>(null));

        var result = await _handler.Handle(new UpdateLoteInventarioCommand(Guid.NewGuid(), "LOT-1", null, FutureDate), CancellationToken.None);

        _ = result.Error.Code.Should().Be("LoteInventario.NotFound");
        _ = result.StatusCode.Should().Be(404);
    }

    [Fact]
    public async Task Handle_ShouldReturnConflict_WhenAnotherBatchOfTheProductHasTheNumber()
    {
        _ = AddLote("LOT-1");
        var editado = AddLote("LOT-2");

        var result = await _handler.Handle(new UpdateLoteInventarioCommand(editado.Id, "LOT-1", null, FutureDate), CancellationToken.None);

        _ = result.Error.Code.Should().Be("LoteInventario.Duplicate");
        _ = result.StatusCode.Should().Be(409);
        _dbContextMock.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldSave_WhenTheNumberIsUnchangedOnTheSameBatch()
    {
        var lote = AddLote("LOT-1");

        var result = await _handler.Handle(new UpdateLoteInventarioCommand(lote.Id, "LOT-1", null, FutureDate.AddDays(10)), CancellationToken.None);

        _ = result.IsSuccess.Should().BeTrue();
        _dbContextMock.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }
}
