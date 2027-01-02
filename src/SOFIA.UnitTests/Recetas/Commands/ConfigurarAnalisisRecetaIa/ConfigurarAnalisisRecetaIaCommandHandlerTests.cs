using FluentAssertions;
using MockQueryable.Moq;
using Moq;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Recetas.Commands.ConfigurarAnalisisRecetaIa;
using SOFIA.Application.Recetas.Queries.GetAnalisisRecetaIa;
using SOFIA.Domain.Entities;
using SOFIA.UnitTests.Security;

namespace SOFIA.UnitTests.Recetas.Commands.ConfigurarAnalisisRecetaIa;

public class ConfigurarAnalisisRecetaIaCommandHandlerTests
{
    private readonly Mock<IApplicationDbContext> _context = new();
    private readonly Mock<ICurrentUser> _currentUser = new();
    private readonly Mock<ILecturaRecetasSettings> _lecturaRecetas = new();
    private readonly Empresa _empresa = EmpresaFactory.WithId(Guid.NewGuid());

    public ConfigurarAnalisisRecetaIaCommandHandlerTests()
    {
        _ = _context.Setup(c => c.Empresas).Returns(new List<Empresa> { _empresa }.BuildMockDbSet().Object);
        _ = _currentUser.Setup(u => u.EmpresaId).Returns(_empresa.Id.ToString());
        _ = _currentUser.Setup(u => u.Name).Returns("Ana Admin");
        _ = _currentUser.Setup(u => u.IsInRole(Rol.AdminRoleName)).Returns(true);
        _ = _lecturaRecetas.Setup(l => l.Habilitada).Returns(true);
    }

    private ConfigurarAnalisisRecetaIaCommandHandler CreateHandler() => new(_context.Object, _currentUser.Object, _lecturaRecetas.Object);

    [Fact]
    public async Task Handle_ShouldOnlyAllowTurningItOff_WhenThePlatformHasItUnavailable()
    {
        _ = _lecturaRecetas.Setup(l => l.Habilitada).Returns(false);
        _empresa.ActivarAnalisisRecetaIa("Ana Admin");

        var desactivar = await CreateHandler().Handle(new ConfigurarAnalisisRecetaIaCommand(false, false), CancellationToken.None);
        var activar = await CreateHandler().Handle(new ConfigurarAnalisisRecetaIaCommand(true, true), CancellationToken.None);

        _ = desactivar.IsSuccess.Should().BeTrue();
        _ = activar.Error.Code.Should().Be("Receta.AnalisisIa.NoDisponible");
        _ = _empresa.AnalisisRecetaIaActivo.Should().BeFalse();
    }

    [Fact]
    public async Task GetAnalisis_ShouldReportItOff_WhenThePlatformHasItUnavailable()
    {
        _ = _lecturaRecetas.Setup(l => l.Habilitada).Returns(false);
        _empresa.ActivarAnalisisRecetaIa("Ana Admin");

        var result = await new GetAnalisisRecetaIaQueryHandler(_context.Object, _currentUser.Object, _lecturaRecetas.Object)
            .Handle(new GetAnalisisRecetaIaQuery(), CancellationToken.None);

        _ = result.Value.Should().Be(new AnalisisRecetaIaDto(false, false, true));
    }

    [Fact]
    public async Task Handle_ShouldRecordWhoAccepted_WhenAnAdminActivates()
    {
        var result = await CreateHandler().Handle(new ConfigurarAnalisisRecetaIaCommand(true, true), CancellationToken.None);

        _ = result.Value.Should().Be(_empresa.Id);
        _ = _empresa.AnalisisRecetaIaActivo.Should().BeTrue();
        _ = _empresa.AnalisisRecetaIaActivadoPor.Should().Be("Ana Admin");
    }

    [Fact]
    public async Task Handle_ShouldTurnItOff_WhenAnAdminDeactivates()
    {
        _empresa.ActivarAnalisisRecetaIa("Ana Admin");

        var result = await CreateHandler().Handle(new ConfigurarAnalisisRecetaIaCommand(false, false), CancellationToken.None);

        _ = result.IsSuccess.Should().BeTrue();
        _ = _empresa.AnalisisRecetaIaActivo.Should().BeFalse();
    }

    [Fact]
    public async Task Handle_ShouldRefuse_WhenTheUserIsNotAnAdmin()
    {
        _ = _currentUser.Setup(u => u.IsInRole(Rol.AdminRoleName)).Returns(false);

        var result = await CreateHandler().Handle(new ConfigurarAnalisisRecetaIaCommand(true, true), CancellationToken.None);

        _ = result.Error.Code.Should().Be("Receta.AnalisisIa.SoloAdmin");
        _ = _empresa.AnalisisRecetaIaActivo.Should().BeFalse();
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(true, true, true)]
    [InlineData(false, false, true)]
    public void Validator_ShouldRequireAcceptance_OnlyWhenActivating(bool activar, bool acepta, bool valido) =>
        _ = new ConfigurarAnalisisRecetaIaCommandValidator()
            .Validate(new ConfigurarAnalisisRecetaIaCommand(activar, acepta))
            .IsValid.Should().Be(valido);
}
