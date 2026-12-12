using FluentAssertions;
using MockQueryable.Moq;
using Moq;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Seguros.Commands.CargaMasivaSeguros;
using SOFIA.Application.Seguros.Commands.CreateAseguradora;
using SOFIA.Application.Seguros.Commands.UpdateAseguradora;
using SOFIA.Domain.Entities;

namespace SOFIA.UnitTests.Seguros.Commands;

public class AseguradoraCommandsTests
{
    private const string Ruc = "20100000001";
    private const string OtroRuc = "20100000002";

    private readonly Mock<IApplicationDbContext> _dbContextMock = new();
    private readonly List<AseguradoraMedica> _aseguradoras = [];
    private readonly List<AseguradoraMedica> _agregadas = [];

    private void SetupContext()
    {
        var dbSet = _aseguradoras.BuildMockDbSet();
        _ = dbSet.Setup(d => d.Add(It.IsAny<AseguradoraMedica>())).Callback<AseguradoraMedica>(_agregadas.Add);
        _ = dbSet.Setup(d => d.FindAsync(It.IsAny<object?[]?>(), It.IsAny<CancellationToken>()))
            .Returns((object?[]? keys, CancellationToken _) => ValueTask.FromResult(_aseguradoras.Find(a => a.Id == (Guid)keys![0]!)));
        _ = _dbContextMock.Setup(c => c.Aseguradoras).Returns(dbSet.Object);
    }

    private AseguradoraMedica Existente(string nombre, string ruc)
    {
        var aseguradora = AseguradoraMedica.Create(nombre, ruc).Value!;
        _aseguradoras.Add(aseguradora);
        return aseguradora;
    }

    [Fact]
    public async Task Create_NewCode_AddsAndSaves()
    {
        SetupContext();

        var result = await new CreateAseguradoraCommandHandler(_dbContextMock.Object)
            .Handle(new CreateAseguradoraCommand("Rimac", Ruc), CancellationToken.None);

        _ = result.IsSuccess.Should().BeTrue();
        _ = _agregadas.Should().ContainSingle().Which.Id.Should().Be(result.Value);
        _dbContextMock.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Create_CodeAlreadyUsed_ReturnsConflictWithoutSaving()
    {
        _ = Existente("Rimac", Ruc);
        SetupContext();

        var result = await new CreateAseguradoraCommandHandler(_dbContextMock.Object)
            .Handle(new CreateAseguradoraCommand("Otra", Ruc), CancellationToken.None);

        _ = result.StatusCode.Should().Be(409);
        _dbContextMock.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Update_UnknownInsurer_ReturnsNotFound()
    {
        SetupContext();

        var result = await new UpdateAseguradoraCommandHandler(_dbContextMock.Object)
            .Handle(new UpdateAseguradoraCommand(Guid.NewGuid(), "Rimac", Ruc), CancellationToken.None);

        _ = result.StatusCode.Should().Be(404);
    }

    [Fact]
    public async Task Update_CodeOfAnotherInsurer_ReturnsConflictAndKeepsTheOldValues()
    {
        _ = Existente("Rimac", Ruc);
        var pacifico = Existente("Pacifico", OtroRuc);
        SetupContext();

        var result = await new UpdateAseguradoraCommandHandler(_dbContextMock.Object)
            .Handle(new UpdateAseguradoraCommand(pacifico.Id, "Pacifico", Ruc), CancellationToken.None);

        _ = result.StatusCode.Should().Be(409);
        _ = pacifico.CodigoIdentificadorNacional.Should().Be(OtroRuc);
    }

    [Fact]
    public async Task Update_OwnCode_Saves()
    {
        var rimac = Existente("Rimac", Ruc);
        SetupContext();

        var result = await new UpdateAseguradoraCommandHandler(_dbContextMock.Object)
            .Handle(new UpdateAseguradoraCommand(rimac.Id, "Rimac Salud", Ruc), CancellationToken.None);

        _ = result.IsSuccess.Should().BeTrue();
        _ = rimac.NombreComercial.Should().Be("Rimac Salud");
    }

    [Fact]
    public async Task BulkUpload_SkipsUsedRepeatedAndInvalidRows()
    {
        _ = Existente("Rimac", Ruc);
        SetupContext();
        var rows = new List<SeguroImportRow> { new("Repetida", Ruc), new("Nueva", OtroRuc), new("Nueva otra vez", OtroRuc), new("", "20100000003") };

        var result = await new CargaMasivaSegurosCommandHandler(_dbContextMock.Object)
            .Handle(new CargaMasivaSegurosCommand(rows), CancellationToken.None);

        _ = result.Value.Should().Be(1);
        _ = _agregadas.Should().ContainSingle().Which.NombreComercial.Should().Be("Nueva");
    }

    [Theory]
    [InlineData("Rimac", Ruc, true)]
    [InlineData("", Ruc, false)]
    [InlineData("Rimac", "", false)]
    public void Validators_RequireNameAndCode(string nombre, string codigo, bool valido)
    {
        var create = new CreateAseguradoraCommandValidator().Validate(new CreateAseguradoraCommand(nombre, codigo));
        var update = new UpdateAseguradoraCommandValidator().Validate(new UpdateAseguradoraCommand(Guid.NewGuid(), nombre, codigo));

        _ = create.IsValid.Should().Be(valido);
        _ = update.IsValid.Should().Be(valido);
    }
}
