using FluentAssertions;
using MockQueryable.Moq;
using Moq;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Recetas.Queries.AnalizarReceta;
using SOFIA.Domain.Entities;
using SOFIA.UnitTests.Security;

namespace SOFIA.UnitTests.Recetas.Queries.AnalizarReceta;

public class AnalizarRecetaQueryHandlerTests
{
    private readonly Mock<IRecetaAnalyzer> _analyzerMock = new();
    private readonly Mock<IBuscadorService> _buscadorMock = new();
    private readonly Mock<IApplicationDbContext> _dbContextMock = new();
    private readonly Mock<ICurrentUser> _currentUserMock = new();
    private readonly Mock<ILecturaRecetasSettings> _lecturaRecetasMock = new();

    private static readonly Guid EmpresaId = Guid.NewGuid();

    public AnalizarRecetaQueryHandlerTests()
    {
        _ = _currentUserMock.Setup(u => u.EmpresaId).Returns(EmpresaId.ToString());
        SetupEmpresa(analisisActivado: true);
        SetupCupo(disponible: true);
        _ = _lecturaRecetasMock.Setup(l => l.Habilitada).Returns(true);
    }

    private void SetupCupo(bool disponible) =>
        _ = _dbContextMock
            .Setup(c => c.ReservarLecturaIaAsync(EmpresaId, It.IsAny<DateTimeOffset>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(disponible);

    private void SetupEmpresa(bool analisisActivado)
    {
        var empresa = EmpresaFactory.WithId(EmpresaId);
        if (analisisActivado)
        {
            empresa.ActivarAnalisisRecetaIa("admin");
        }

        _ = _dbContextMock.Setup(c => c.Empresas).Returns(new List<Empresa> { empresa }.BuildMockDbSet().Object);
    }

    private AnalizarRecetaQueryHandler CreateHandler() =>
        new(_analyzerMock.Object, _buscadorMock.Object, _dbContextMock.Object, _currentUserMock.Object, _lecturaRecetasMock.Object);

    [Fact]
    public async Task Handle_ShouldRejectWithoutCallingTheAi_WhenThePlatformHasItUnavailable()
    {
        _ = _lecturaRecetasMock.Setup(l => l.Habilitada).Returns(false);

        var result = await CreateHandler().Handle(new AnalizarRecetaQuery(Stream.Null, null), CancellationToken.None);

        _ = result.Error.Code.Should().Be("Receta.AnalisisIa.NoDisponible");
        _ = result.StatusCode.Should().Be(409);
        _analyzerMock.VerifyNoOtherCalls();
    }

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

    [Fact]
    public async Task Handle_ShouldRejectWithoutCallingTheAi_WhenTheReadingsAreUsedUp()
    {
        SetupCupo(disponible: false);

        var result = await CreateHandler().Handle(new AnalizarRecetaQuery(Stream.Null, null), CancellationToken.None);

        _ = result.Error.Code.Should().Be("Plan.LimiteLecturasIa");
        _ = result.Error.Params!["limite"].Should().Be("30");
        _ = result.StatusCode.Should().Be(409);
        _analyzerMock.Verify(
            a => a.InterpretarRecetaAsync(It.IsAny<Stream>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldGiveTheReadingBack_WhenTheAiFails()
    {
        _ = _analyzerMock
            .Setup(a => a.InterpretarRecetaAsync(It.IsAny<Stream>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("boom"));

        var act = () => CreateHandler().Handle(new AnalizarRecetaQuery(Stream.Null, null), CancellationToken.None);

        _ = await act.Should().ThrowAsync<InvalidOperationException>();
        _dbContextMock.Verify(c => c.DevolverLecturaIaAsync(EmpresaId, It.IsAny<DateTimeOffset>(), CancellationToken.None), Times.Once);
    }

    [Fact]
    public async Task Handle_ShouldNotSendTheImageAnywhere_WhenTheCompanyHasNotActivatedTheAnalysis()
    {
        SetupEmpresa(analisisActivado: false);

        var result = await CreateHandler().Handle(new AnalizarRecetaQuery(Stream.Null, null), CancellationToken.None);

        _ = result.Error.Code.Should().Be("Receta.AnalisisIa.NoActivado");
        _analyzerMock.Verify(
            a => a.InterpretarRecetaAsync(It.IsAny<Stream>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
