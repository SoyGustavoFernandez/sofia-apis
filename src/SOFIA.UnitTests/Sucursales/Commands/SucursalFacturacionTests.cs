using FluentAssertions;
using FluentValidation.TestHelper;
using MockQueryable.Moq;
using Moq;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Sucursales.Commands.CreateSucursal;
using SOFIA.Application.Sucursales.Commands.UpdateSucursal;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;

namespace SOFIA.UnitTests.Sucursales.Commands;

// Establishment code and print format of a branch, both optional so today's requests keep working
public class SucursalFacturacionTests
{
    private readonly Mock<IApplicationDbContext> _dbContextMock = new();
    private readonly List<Sucursal> _agregadas = [];
    private readonly Sucursal _entity = Sucursal.Create("Sede", "Av. Uno 123", "K-001").Value!;

    public SucursalFacturacionTests()
    {
        var setMock = new List<Sucursal> { _entity }.BuildMockDbSet();
        _ = setMock.Setup(m => m.FindAsync(It.IsAny<object[]>(), It.IsAny<CancellationToken>())).Returns(ValueTask.FromResult<Sucursal?>(_entity));
        _ = setMock.Setup(m => m.Add(It.IsAny<Sucursal>())).Callback<Sucursal>(_agregadas.Add);
        _ = _dbContextMock.Setup(c => c.Sucursales).Returns(setMock.Object);
        _ = _dbContextMock.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        _ = _dbContextMock.Setup(c => c.Empresas).Returns(new List<Empresa>().BuildMockDbSet().Object);
    }

    private CreateSucursalCommandHandler CreateHandler()
    {
        var currentUser = new Mock<ICurrentUser>();
        _ = currentUser.Setup(c => c.IsAuthenticated).Returns(true);
        _ = currentUser.Setup(c => c.EmpresaId).Returns(Guid.NewGuid().ToString());
        return new CreateSucursalCommandHandler(_dbContextMock.Object, currentUser.Object);
    }

    private UpdateSucursalCommand Update(string? codigo, string? formato) =>
        new() { Id = _entity.Id, Nombre = "Sede", DireccionFisica = "Av. Uno 123", NumeroLicencia = "K-001", CodigoEstablecimiento = codigo, FormatoImpresion = formato };

    [Fact]
    public async Task Handle_CreateWithBillingFields_StoresThem()
    {
        var result = await CreateHandler().Handle(
            new CreateSucursalCommand { Nombre = "Anexo", DireccionFisica = "Av. Dos 9", NumeroLicencia = "K-002", CodigoEstablecimiento = "0001", FormatoImpresion = FormatoImpresion.A4 },
            CancellationToken.None);

        _ = result.IsSuccess.Should().BeTrue();
        var sucursal = _agregadas.Should().ContainSingle().Subject;
        _ = sucursal.CodigoEstablecimiento.Should().Be("0001");
        _ = sucursal.FormatoImpresion.Should().Be(FormatoImpresion.A4);
    }

    [Fact]
    public async Task Handle_CreateWithoutBillingFields_UsesTicket80AndNoCode()
    {
        _ = await CreateHandler().Handle(new CreateSucursalCommand { Nombre = "Anexo", DireccionFisica = "Av. Dos 9", NumeroLicencia = "K-002" }, CancellationToken.None);

        var sucursal = _agregadas.Should().ContainSingle().Subject;
        _ = sucursal.CodigoEstablecimiento.Should().BeNull();
        _ = sucursal.FormatoImpresion.Should().Be(FormatoImpresion.Ticket80);
    }

    [Fact]
    public async Task Handle_UpdateWithNullFields_KeepsTheStoredValues()
    {
        _ = _entity.ConfigurarFacturacion("0002", FormatoImpresion.Ticket58);

        var result = await new UpdateSucursalCommandHandler(_dbContextMock.Object).Handle(Update(null, null), CancellationToken.None);

        _ = result.IsSuccess.Should().BeTrue();
        _ = _entity.CodigoEstablecimiento.Should().Be("0002");
        _ = _entity.FormatoImpresion.Should().Be(FormatoImpresion.Ticket58);
    }

    [Fact]
    public async Task Handle_UpdateWithEmptyCode_ClearsItAndChangesTheFormat()
    {
        _ = _entity.ConfigurarFacturacion("0002", null);

        _ = await new UpdateSucursalCommandHandler(_dbContextMock.Object).Handle(Update(string.Empty, FormatoImpresion.A4), CancellationToken.None);

        _ = _entity.CodigoEstablecimiento.Should().BeNull();
        _ = _entity.FormatoImpresion.Should().Be(FormatoImpresion.A4);
    }

    [Fact]
    public async Task Handle_UpdateWithInvalidFormat_FailsWithoutSaving()
    {
        var result = await new UpdateSucursalCommandHandler(_dbContextMock.Object).Handle(Update(null, "A4"), CancellationToken.None);

        _ = result.Error.Code.Should().Be("Sucursal.FormatoImpresion.Invalido");
        _dbContextMock.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("001")]
    [InlineData("00001")]
    [InlineData("00A1")]
    public void Validate_EstablishmentCodeThatIsNotFourDigits_Fails(string codigo)
    {
        _ = new CreateSucursalCommandValidator().TestValidate(new CreateSucursalCommand { Nombre = "S", DireccionFisica = "D", NumeroLicencia = "L", CodigoEstablecimiento = codigo })
            .ShouldHaveValidationErrorFor(x => x.CodigoEstablecimiento);
        _ = new UpdateSucursalCommandValidator().TestValidate(Update(codigo, null)).ShouldHaveValidationErrorFor(x => x.CodigoEstablecimiento);
    }

    [Theory]
    [InlineData("A4")]
    [InlineData("ticket")]
    [InlineData("")]
    public void Validate_UnknownPrintFormat_Fails(string formato)
    {
        _ = new CreateSucursalCommandValidator().TestValidate(new CreateSucursalCommand { Nombre = "S", DireccionFisica = "D", NumeroLicencia = "L", FormatoImpresion = formato })
            .ShouldHaveValidationErrorFor(x => x.FormatoImpresion);
        _ = new UpdateSucursalCommandValidator().TestValidate(Update(null, formato)).ShouldHaveValidationErrorFor(x => x.FormatoImpresion);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", "a4")]
    [InlineData("0000", "ticket58")]
    public void Validate_ValidBillingFields_HaveNoErrors(string? codigo, string? formato)
    {
        var result = new UpdateSucursalCommandValidator().TestValidate(Update(codigo, formato));

        result.ShouldNotHaveValidationErrorFor(x => x.CodigoEstablecimiento);
        result.ShouldNotHaveValidationErrorFor(x => x.FormatoImpresion);
    }
}
