using FluentAssertions;
using MockQueryable.Moq;
using Moq;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Seguros.Commands.DeleteAseguradora;
using SOFIA.Domain.Entities;

namespace SOFIA.UnitTests.Seguros.Commands.DeleteAseguradora;

public class DeleteAseguradoraCommandHandlerTests
{
    private readonly Mock<IApplicationDbContext> _dbContextMock = new();
    private readonly Mock<Microsoft.EntityFrameworkCore.DbSet<AseguradoraMedica>> _aseguradorasMock;
    private readonly List<AseguradoraMedica> _aseguradoras = [];
    private readonly DeleteAseguradoraCommandHandler _handler;

    public DeleteAseguradoraCommandHandlerTests()
    {
        _aseguradorasMock = _aseguradoras.BuildMockDbSet();
        _ = _dbContextMock.Setup(c => c.Aseguradoras).Returns(_aseguradorasMock.Object);
        _ = _dbContextMock.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        SetupReclamos();
        _handler = new DeleteAseguradoraCommandHandler(_dbContextMock.Object);
    }

    private void SetupReclamos(params VentaReclamoSeguro[] reclamos) =>
        _dbContextMock.Setup(c => c.VentasReclamosSeguro).Returns(reclamos.ToList().BuildMockDbSet().Object);

    [Fact]
    public async Task Handle_ShouldReturnNotFound_WhenAseguradoraDoesNotExist()
    {
        var result = await _handler.Handle(new DeleteAseguradoraCommand(Guid.NewGuid()), CancellationToken.None);

        _ = result.IsFailure.Should().BeTrue();
        _ = result.Error.Code.Should().Be("NotFound");
    }

    [Fact]
    public async Task Handle_ShouldReturnConflict_WhenReferencedByAClaim()
    {
        var aseguradora = AseguradoraMedica.Create("Rimac", "20100000001").Value!;
        _aseguradoras.Add(aseguradora);
        SetupReclamos(VentaReclamoSeguro.Create(Guid.NewGuid(), aseguradora.Id, 50m, 10m, "Pendiente", null).Value!);

        var result = await _handler.Handle(new DeleteAseguradoraCommand(aseguradora.Id), CancellationToken.None);

        _ = result.IsFailure.Should().BeTrue();
        _ = result.Error.Code.Should().Be("Aseguradora.InUse");
        _ = result.StatusCode.Should().Be(409);
        _aseguradorasMock.Verify(m => m.Remove(It.IsAny<AseguradoraMedica>()), Times.Never);
        _dbContextMock.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldRemoveAndSave_WhenNotReferenced()
    {
        var aseguradora = AseguradoraMedica.Create("Rimac", "20100000001").Value!;
        _aseguradoras.Add(aseguradora);

        var result = await _handler.Handle(new DeleteAseguradoraCommand(aseguradora.Id), CancellationToken.None);

        _ = result.IsSuccess.Should().BeTrue();
        _aseguradorasMock.Verify(m => m.Remove(aseguradora), Times.Once);
        _dbContextMock.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }
}
