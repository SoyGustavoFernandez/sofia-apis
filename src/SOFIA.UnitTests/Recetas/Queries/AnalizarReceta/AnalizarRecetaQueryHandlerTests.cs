using FluentAssertions;
using Moq;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Recetas.Queries.AnalizarReceta;
using SOFIA.Domain.Entities;

namespace SOFIA.UnitTests.Recetas.Queries.AnalizarReceta;

public class AnalizarRecetaQueryHandlerTests
{
    private readonly Mock<IRecetaAnalyzer> _analyzerMock = new();
    private readonly Mock<IBuscadorService> _buscadorMock = new();
    private readonly Mock<IApplicationDbContext> _dbContextMock = new();
    private readonly Mock<ICurrentUser> _currentUserMock = new();

    private AnalizarRecetaQueryHandler CreateHandler() =>
        new(_analyzerMock.Object, _buscadorMock.Object, _dbContextMock.Object, _currentUserMock.Object);

    private void SetupDigemid(bool found)
    {
        _ = _analyzerMock
            .Setup(a => a.InterpretarRecetaAsync(It.IsAny<Stream>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new MedicamentoInterpretadoDto { NombreDetectado = "Paracetamol", NivelConfianza = 0.5 }]);

        var candidatos = found
            ? new List<DigemidCatalogoProducto> { DigemidCatalogoProducto.Create("COD1", "PARACETAMOL", "500 mg", null, null, null, null, "A").Value! }
            : [];
        _ = _buscadorMock
            .Setup(b => b.BuscarEnDigemidAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(candidatos);
    }

    [Fact]
    public async Task Handle_ShouldGiveHigherConfidence_WhenMedicamentoIsValidatedByDigemid()
    {
        SetupDigemid(found: true);

        var result = await CreateHandler().Handle(new AnalizarRecetaQuery(Stream.Null, null), CancellationToken.None);

        _ = result.Value!.Single().ConfianzaFinal.Should().Be(0.7);
        _ = result.Value!.Single().ValidadoPorDigemid.Should().BeTrue();
    }

    [Fact]
    public async Task Handle_ShouldGiveLowerConfidence_WhenMedicamentoIsNotFoundInDigemid()
    {
        SetupDigemid(found: false);

        var result = await CreateHandler().Handle(new AnalizarRecetaQuery(Stream.Null, null), CancellationToken.None);

        _ = result.Value!.Single().ConfianzaFinal.Should().Be(0.66);
        _ = result.Value!.Single().ValidadoPorDigemid.Should().BeFalse();
    }
}
