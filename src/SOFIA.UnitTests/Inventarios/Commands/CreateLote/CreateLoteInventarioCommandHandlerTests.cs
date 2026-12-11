using FluentAssertions;
using MockQueryable.Moq;
using Moq;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Inventarios.Commands.CreateLote;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;

namespace SOFIA.UnitTests.Inventarios.Commands.CreateLote;

public class CreateLoteInventarioCommandHandlerTests
{
    private static readonly DateTimeOffset FutureDate = DateTimeOffset.UtcNow.AddYears(1);

    private readonly Mock<IApplicationDbContext> _dbContextMock = new();
    private readonly Medicamento _producto = Medicamento.Create("COD-001", "Aspirina", Guid.NewGuid(), Guid.NewGuid(), CondicionVenta.VentaLibreOTC).Value!;
    private readonly List<LoteInventario> _lotes = [];
    private readonly CreateLoteInventarioHandler _handler;

    public CreateLoteInventarioCommandHandlerTests()
    {
        _ = _dbContextMock.Setup(c => c.Medicamentos).Returns(new List<Medicamento> { _producto }.BuildMockDbSet().Object);
        _ = _dbContextMock.Setup(c => c.LotesInventario).Returns(() => _lotes.BuildMockDbSet().Object);
        _ = _dbContextMock.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        _handler = new CreateLoteInventarioHandler(_dbContextMock.Object);
    }

    [Fact]
    public async Task Handle_ShouldReturnNotFound_WhenProductDoesNotExist()
    {
        var result = await _handler.Handle(new CreateLoteInventarioCommand(Guid.NewGuid(), "LOT-1", null, FutureDate), CancellationToken.None);

        _ = result.Error.Code.Should().Be("Medicamento.NotFound");
        _ = result.StatusCode.Should().Be(404);
    }

    [Fact]
    public async Task Handle_ShouldReturnConflict_WhenTheBatchNumberAlreadyExistsForTheProduct()
    {
        _lotes.Add(LoteInventario.Create(_producto.Id, "LOT-1", null, FutureDate).Value!);

        var result = await _handler.Handle(new CreateLoteInventarioCommand(_producto.Id, "LOT-1", null, FutureDate), CancellationToken.None);

        _ = result.Error.Code.Should().Be("LoteInventario.Duplicate");
        _ = result.StatusCode.Should().Be(409);
        _dbContextMock.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldCreateTheBatch_WhenTheNumberIsNew()
    {
        var result = await _handler.Handle(new CreateLoteInventarioCommand(_producto.Id, "LOT-2", null, FutureDate), CancellationToken.None);

        _ = result.IsSuccess.Should().BeTrue();
        _ = result.StatusCode.Should().Be(201);
        _dbContextMock.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }
}
