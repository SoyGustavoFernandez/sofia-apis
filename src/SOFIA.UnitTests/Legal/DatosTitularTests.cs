using FluentAssertions;
using MockQueryable.Moq;
using Moq;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Legal.Commands.GuardarDatosTitular;
using SOFIA.Domain.Entities;

namespace SOFIA.UnitTests.Legal;

public class DatosTitularTests
{
    private static readonly GuardarDatosTitularCommand Valido = new()
    {
        RazonSocial = "Titular de Prueba SAC",
        Ruc = "20123456789",
        Domicilio = "Av. Prueba 123, Lima",
        Correo = "soporte@sofia.test",
        Telefono = "51987654321",
    };

    private readonly Mock<IApplicationDbContext> _context = new();
    private readonly Mock<ICurrentUser> _currentUser = new();

    private Task<Domain.Common.Result<Guid>> Guardar(GuardarDatosTitularCommand command) =>
        new GuardarDatosTitularCommandHandler(_context.Object, _currentUser.Object).Handle(command, CancellationToken.None);

    [Fact]
    public async Task Handle_ShouldReturnForbidden_WhenCallerIsNotPlatformAdmin()
    {
        var result = await Guardar(Valido);

        _ = result.StatusCode.Should().Be(403);
        _context.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldUpdateTheSingleRow_WhenItExists()
    {
        _ = _currentUser.Setup(u => u.EsAdminPlataforma).Returns(true);
        var existente = PlataformaDatosTitular.Create("Antes", null, "Calle 1", "antes@sofia.test", "51911111111").Value!;
        var set = new List<PlataformaDatosTitular> { existente }.BuildMockDbSet();
        _ = _context.Setup(c => c.PlataformaDatosTitulares).Returns(set.Object);

        var result = await Guardar(Valido);

        _ = result.Value.Should().Be(existente.Id);
        _ = existente.RazonSocial.Should().Be(Valido.RazonSocial);
        _ = existente.Ruc.Should().Be(Valido.Ruc);
        set.Verify(s => s.Add(It.IsAny<PlataformaDatosTitular>()), Times.Never);
    }

    [Fact]
    public void Validator_ShouldPass_WithoutRuc() =>
        _ = new GuardarDatosTitularCommandValidator().Validate(Valido with { Ruc = null }).IsValid.Should().BeTrue();

    [Theory]
    [InlineData("RazonSocial", "")]
    [InlineData("Ruc", "123")]
    [InlineData("Domicilio", "")]
    [InlineData("Correo", "sin-arroba")]
    [InlineData("Telefono", "+51 987")]
    public void ValidatorAndEntity_ShouldRejectTheSameBadField(string campo, string valor)
    {
        var command = campo switch
        {
            "RazonSocial" => Valido with { RazonSocial = valor },
            "Ruc" => Valido with { Ruc = valor },
            "Domicilio" => Valido with { Domicilio = valor },
            "Correo" => Valido with { Correo = valor },
            _ => Valido with { Telefono = valor },
        };

        var validacion = new GuardarDatosTitularCommandValidator().Validate(command);
        var entidad = PlataformaDatosTitular.Create(command.RazonSocial, command.Ruc, command.Domicilio, command.Correo, command.Telefono);

        _ = validacion.Errors.Should().Contain(e => e.PropertyName == campo);
        _ = entidad.Error.Code.Should().Be($"DatosTitular.{campo}");
    }
}
