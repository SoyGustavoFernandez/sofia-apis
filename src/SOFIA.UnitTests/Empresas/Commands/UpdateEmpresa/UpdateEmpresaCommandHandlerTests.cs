using FluentAssertions;
using MockQueryable.Moq;
using Moq;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Empresas.Commands.UpdateEmpresa;
using SOFIA.Domain.Entities;

namespace SOFIA.UnitTests.Empresas.Commands.UpdateEmpresa;

public class UpdateEmpresaCommandHandlerTests
{
    private readonly Mock<IApplicationDbContext> _dbContextMock = new();
    private readonly Empresa _empresa = Empresa.Create("Botica Sol").Value!;

    public UpdateEmpresaCommandHandlerTests()
    {
        _ = _dbContextMock.Setup(c => c.Empresas).Returns(new List<Empresa> { _empresa }.BuildMockDbSet().Object);
        _ = _dbContextMock.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
    }

    private Task<SOFIA.Domain.Common.Result> Enviar(bool? exigir) =>
        new UpdateEmpresaCommandHandler(_dbContextMock.Object)
            .Handle(new UpdateEmpresaCommand { Id = _empresa.Id, Nombre = "Botica Sol", ExigirRegistroReceta = exigir }, CancellationToken.None);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Handle_ShouldSwitchThePrescriptionPolicy_WhenTheClientSendsIt(bool exigir)
    {
        _empresa.CambiarExigirRegistroReceta(!exigir);

        var result = await Enviar(exigir);

        _ = result.IsSuccess.Should().BeTrue();
        _ = _empresa.ExigirRegistroReceta.Should().Be(exigir);
    }

    [Fact]
    public async Task Handle_ShouldKeepThePrescriptionPolicy_WhenTheClientOmitsIt()
    {
        _empresa.CambiarExigirRegistroReceta(true);

        var result = await Enviar(null);

        _ = result.IsSuccess.Should().BeTrue();
        _ = _empresa.ExigirRegistroReceta.Should().BeTrue();
    }

    [Fact]
    public void GetAuditEntry_ShouldRecordThePolicy_OnlyWhenItWasSent()
    {
        _ = new UpdateEmpresaCommand { Id = _empresa.Id, ExigirRegistroReceta = true }.GetAuditEntry(null)!.Detalle.Should().Be("ExigirRegistroReceta=True");
        _ = new UpdateEmpresaCommand { Id = _empresa.Id }.GetAuditEntry(null)!.Detalle.Should().BeNull();
    }
}
