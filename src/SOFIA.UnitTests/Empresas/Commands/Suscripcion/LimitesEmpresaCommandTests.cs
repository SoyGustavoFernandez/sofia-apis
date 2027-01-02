using FluentAssertions;
using FluentValidation.TestHelper;
using MockQueryable.Moq;
using Moq;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Empresas.Commands.AgregarLecturasIa;
using SOFIA.Application.Empresas.Commands.AjustarLimitesEmpresa;
using SOFIA.Domain.Entities;
using SOFIA.UnitTests.Security;

namespace SOFIA.UnitTests.Empresas.Commands.Suscripcion;

public class LimitesEmpresaCommandTests
{
    private readonly Mock<IApplicationDbContext> _dbContextMock = new();
    private readonly Mock<ICurrentUser> _currentUserMock = new();
    private readonly Mock<ILecturaRecetasSettings> _lecturaRecetasMock = new();
    private readonly Empresa _cliente = EmpresaFactory.WithId(Guid.NewGuid());

    public LimitesEmpresaCommandTests()
    {
        _ = _currentUserMock.Setup(u => u.EsAdminPlataforma).Returns(true);
        _ = _lecturaRecetasMock.Setup(l => l.Habilitada).Returns(true);
        _ = _dbContextMock.Setup(c => c.Empresas).Returns(new List<Empresa> { _cliente }.BuildMockDbSet().Object);
    }

    [Fact]
    public async Task Ajustar_ShouldSaveTheCompanyLimits()
    {
        var handler = new AjustarLimitesEmpresaCommandHandler(_dbContextMock.Object, _currentUserMock.Object);

        var result = await handler.Handle(new AjustarLimitesEmpresaCommand { Id = _cliente.Id, LimiteSucursales = 4 }, CancellationToken.None);

        _ = result.IsSuccess.Should().BeTrue();
        _ = _cliente.LimiteSucursales.Should().Be(4);
        _dbContextMock.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AgregarLecturas_ShouldAddOneHundredPerPack()
    {
        var handler = new AgregarLecturasIaCommandHandler(_dbContextMock.Object, _currentUserMock.Object, _lecturaRecetasMock.Object);

        _ = await handler.Handle(new AgregarLecturasIaCommand { Id = _cliente.Id, Paquetes = 2 }, CancellationToken.None);

        _ = _cliente.LecturasExtra.Should().Be(200);
    }

    [Fact]
    public async Task AgregarLecturas_ShouldBeRejected_WhenThePlatformHasThemUnavailable()
    {
        _ = _lecturaRecetasMock.Setup(l => l.Habilitada).Returns(false);

        var result = await new AgregarLecturasIaCommandHandler(_dbContextMock.Object, _currentUserMock.Object, _lecturaRecetasMock.Object)
            .Handle(new AgregarLecturasIaCommand { Id = _cliente.Id, Paquetes = 1 }, CancellationToken.None);

        _ = result.Error.Code.Should().Be("Receta.AnalisisIa.NoDisponible");
        _ = _cliente.LecturasExtra.Should().Be(0);
    }

    [Fact]
    public async Task BothCommands_ShouldBeForbidden_WhenCallerIsNotPlatformAdmin()
    {
        _ = _currentUserMock.Setup(u => u.EsAdminPlataforma).Returns(false);

        var ajuste = await new AjustarLimitesEmpresaCommandHandler(_dbContextMock.Object, _currentUserMock.Object)
            .Handle(new AjustarLimitesEmpresaCommand { Id = _cliente.Id, LimiteUsuarios = 99 }, CancellationToken.None);
        var paquete = await new AgregarLecturasIaCommandHandler(_dbContextMock.Object, _currentUserMock.Object, _lecturaRecetasMock.Object)
            .Handle(new AgregarLecturasIaCommand { Id = _cliente.Id, Paquetes = 1 }, CancellationToken.None);

        _ = ajuste.StatusCode.Should().Be(403);
        _ = paquete.StatusCode.Should().Be(403);
        _ = _cliente.LimiteUsuarios.Should().BeNull();
        _ = _cliente.LecturasExtra.Should().Be(0);
    }

    [Fact]
    public void Validators_ShouldRejectValuesOutOfRange()
    {
        _ = new AjustarLimitesEmpresaCommandValidator()
            .TestValidate(new AjustarLimitesEmpresaCommand { Id = _cliente.Id, LimiteSucursales = 0 })
            .ShouldHaveValidationErrorFor(x => x.LimiteSucursales);
        _ = new AgregarLecturasIaCommandValidator()
            .TestValidate(new AgregarLecturasIaCommand { Id = _cliente.Id, Paquetes = 0 })
            .ShouldHaveValidationErrorFor(x => x.Paquetes);
    }
}
