using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using MockQueryable.Moq;
using Moq;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Legal;
using SOFIA.Application.Legal.Commands.AceptarTerminos;
using SOFIA.Application.Legal.Queries.GetEstadoTerminos;
using SOFIA.Domain.Entities;

namespace SOFIA.UnitTests.Legal;

public class TerminosCommandHandlerTests
{
    private readonly Mock<IApplicationDbContext> _context = new();
    private readonly Mock<ICurrentUser> _currentUser = new();
    private Mock<DbSet<AceptacionTerminos>> _aceptaciones = new();

    public TerminosCommandHandlerTests()
    {
        _ = _currentUser.Setup(u => u.IsInRole(Rol.AdminRoleName)).Returns(true);
        _ = _currentUser.Setup(u => u.EmpresaId).Returns(Guid.NewGuid().ToString());
        _ = _currentUser.Setup(u => u.CuentaId).Returns(Guid.NewGuid().ToString());
        SetupAceptaciones();
    }

    private void SetupAceptaciones(params AceptacionTerminos[] existentes)
    {
        _aceptaciones = existentes.ToList().BuildMockDbSet();
        _ = _context.Setup(c => c.AceptacionesTerminos).Returns(_aceptaciones.Object);
    }

    private static AceptacionTerminos Aceptacion(string version) =>
        AceptacionTerminos.Create(Guid.NewGuid(), Guid.NewGuid(), "admin", version, null);

    private Task<Domain.Common.Result<Guid>> Aceptar() =>
        new AceptarTerminosCommandHandler(_context.Object, _currentUser.Object)
            .Handle(new AceptarTerminosCommand(TerminosVigentes.Version), CancellationToken.None);

    private async Task<bool> EstaPendiente() =>
        (await new GetEstadoTerminosQueryHandler(_context.Object, _currentUser.Object)
            .Handle(new GetEstadoTerminosQuery(), CancellationToken.None)).Value!.PendienteDeAceptar;

    [Fact]
    public async Task Aceptar_ShouldRecordWhoAndWhichVersion_WhenCallerIsAdmin()
    {
        AceptacionTerminos? creada = null;
        _ = _aceptaciones.Setup(s => s.Add(It.IsAny<AceptacionTerminos>())).Callback<AceptacionTerminos>(a => creada = a);

        var result = await Aceptar();

        _ = result.IsSuccess.Should().BeTrue();
        _ = creada!.Version.Should().Be(TerminosVigentes.Version);
        _ = creada.CuentaId.ToString().Should().Be(_currentUser.Object.CuentaId);
        _context.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Aceptar_ShouldReturnForbidden_WhenCallerIsNotAdmin()
    {
        _ = _currentUser.Setup(u => u.IsInRole(Rol.AdminRoleName)).Returns(false);

        var result = await Aceptar();

        _ = result.StatusCode.Should().Be(403);
        _ = result.Error.Code.Should().Be("Terminos.SoloAdmin");
        _context.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Aceptar_ShouldKeepTheFirstRecord_WhenAlreadyAccepted()
    {
        var previa = Aceptacion(TerminosVigentes.Version);
        SetupAceptaciones(previa);

        var result = await Aceptar();

        _ = result.Value.Should().Be(previa.Id);
        _context.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Estado_ShouldBePending_WhenOnlyAnOlderVersionWasAccepted()
    {
        SetupAceptaciones(Aceptacion("2000-01-01"));

        _ = (await EstaPendiente()).Should().BeTrue();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task Estado_ShouldNotAsk_UsersWhoCannotAcceptForTheCompany(bool admin, bool operador)
    {
        _ = _currentUser.Setup(u => u.IsInRole(Rol.AdminRoleName)).Returns(admin);
        _ = _currentUser.Setup(u => u.EsAdminPlataforma).Returns(operador);

        _ = (await EstaPendiente()).Should().BeFalse();
    }

    [Theory]
    [InlineData(TerminosVigentes.Version, true)]
    [InlineData("2000-01-01", false)]
    public void Validator_ShouldOnlyAcceptTheCurrentVersion(string version, bool valido) =>
        _ = new AceptarTerminosCommandValidator().Validate(new AceptarTerminosCommand(version)).IsValid.Should().Be(valido);
}
