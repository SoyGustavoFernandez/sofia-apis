using FluentAssertions;
using MockQueryable.Moq;
using Moq;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Empresas.Common;
using SOFIA.Domain.Entities;
using SOFIA.UnitTests.Security;

namespace SOFIA.UnitTests.Empresas.Commands.Suscripcion;

public class CupoPlanTests
{
    private readonly Mock<IApplicationDbContext> _dbContextMock = new();
    private readonly Empresa _botica = EmpresaFactory.WithId(Guid.NewGuid());

    public CupoPlanTests()
    {
        _ = _botica.ActivarSuscripcion(DateTimeOffset.UtcNow.AddDays(30), PlanSuscripcion.Botica);
        _ = _dbContextMock.Setup(c => c.Empresas).Returns(new List<Empresa> { _botica }.BuildMockDbSet().Object);
    }

    private void ConCuentas(int activas, int inactivas = 0)
    {
        var cuentas = Enumerable.Range(0, activas + inactivas)
            .Select(i => Cuenta.Create(Guid.NewGuid(), $"usuario{i}", "hash", _botica.Id).Value!)
            .ToList();
        cuentas.Skip(activas).ToList().ForEach(c => c.ToggleActive());
        _ = _dbContextMock.Setup(c => c.Cuentas).Returns(cuentas.BuildMockDbSet().Object);
    }

    private void ConSucursales(int cantidad)
    {
        var sucursales = Enumerable.Range(0, cantidad)
            .Select(i => Sucursal.Create("Sede", "Av. Uno 123", $"K-{i}", null, _botica.Id).Value!)
            .ToList();
        sucursales.ForEach(s => s.GetType().GetProperty(nameof(Sucursal.TenantId))!.SetValue(s, _botica.Id));
        _ = _dbContextMock.Setup(c => c.Sucursales).Returns(sucursales.BuildMockDbSet().Object);
    }

    [Fact]
    public async Task Usuarios_ShouldCountOnlyActiveAccounts()
    {
        ConCuentas(activas: 2, inactivas: 5);

        var result = await _dbContextMock.Object.ValidarCupoUsuariosAsync(_botica.Id, CancellationToken.None);

        _ = result.IsSuccess.Should().BeTrue();
        _dbContextMock.Verify(c => c.BloquearEmpresaAsync(_botica.Id, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Usuarios_ShouldBeRejected_AtTheLimit()
    {
        ConCuentas(activas: 3);

        var result = await _dbContextMock.Object.ValidarCupoUsuariosAsync(_botica.Id, CancellationToken.None);

        _ = result.Error.Code.Should().Be("Plan.LimiteUsuarios");
        _ = result.Error.Params!["limite"].Should().Be("3");
        _ = result.StatusCode.Should().Be(409);
    }

    [Theory]
    [InlineData(0, 1, true)]
    [InlineData(0, 2, false)]
    [InlineData(1, 1, false)]
    [InlineData(4, 1, false)]
    public async Task Sucursales_ShouldFitInThePlan(int actuales, int nuevas, bool cabe)
    {
        ConSucursales(actuales);

        var result = await _dbContextMock.Object.ValidarCupoSucursalesAsync(_botica.Id, nuevas, CancellationToken.None);

        _ = result.IsSuccess.Should().Be(cabe);
    }
}
