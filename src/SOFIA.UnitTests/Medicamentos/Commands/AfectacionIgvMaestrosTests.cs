using FluentAssertions;
using FluentValidation.TestHelper;
using MockQueryable.Moq;
using Moq;
using SOFIA.Application.CatalogoServicios.Commands.CreateServicioCatalogo;
using SOFIA.Application.CatalogoServicios.Commands.UpdateServicioCatalogo;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Medicamentos.Commands.CreateMedicamento;
using SOFIA.Application.Medicamentos.Commands.UpdateMedicamento;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;

namespace SOFIA.UnitTests.Medicamentos.Commands;

// IGV affectation of products and services: optional on every request, Gravado on create and unchanged on update when omitted
public class AfectacionIgvMaestrosTests
{
    private static readonly Laboratorio Lab = Laboratorio.Create("Lab Uno", null).Value!;
    private static readonly UnidadMedida Und = UnidadMedida.Create("UND", "Unidad").Value!;

    private readonly Mock<IApplicationDbContext> _dbContextMock = new();
    private readonly List<Medicamento> _medicamentosAgregados = [];
    private readonly List<ServicioCatalogo> _serviciosAgregados = [];

    private void SetupMedicamentos(Medicamento? existente = null)
    {
        var setMock = (existente is null ? new List<Medicamento>() : [existente]).BuildMockDbSet();
        _ = setMock.Setup(m => m.Add(It.IsAny<Medicamento>())).Callback<Medicamento>(_medicamentosAgregados.Add);
        _ = setMock.Setup(m => m.FindAsync(It.IsAny<object[]>(), It.IsAny<CancellationToken>())).Returns(ValueTask.FromResult(existente));
        _ = _dbContextMock.Setup(c => c.Medicamentos).Returns(setMock.Object);
        _ = _dbContextMock.Setup(c => c.Laboratorios).Returns(new List<Laboratorio> { Lab }.BuildMockDbSet().Object);
        _ = _dbContextMock.Setup(c => c.UnidadesMedida).Returns(new List<UnidadMedida> { Und }.BuildMockDbSet().Object);
        _ = _dbContextMock.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
    }

    private void SetupServicios(ServicioCatalogo? existente = null)
    {
        var setMock = (existente is null ? new List<ServicioCatalogo>() : [existente]).BuildMockDbSet();
        _ = setMock.Setup(m => m.Add(It.IsAny<ServicioCatalogo>())).Callback<ServicioCatalogo>(_serviciosAgregados.Add);
        _ = _dbContextMock.Setup(c => c.ServiciosCatalogo).Returns(setMock.Object);
        _ = _dbContextMock.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
    }

    [Theory]
    [InlineData(null, AfectacionIgv.Gravado)]
    [InlineData(AfectacionIgv.Exonerado, AfectacionIgv.Exonerado)]
    [InlineData(AfectacionIgv.Inafecto, AfectacionIgv.Inafecto)]
    public async Task Handle_CreateMedicamento_StoresTheAffectationOrGravado(AfectacionIgv? pedida, AfectacionIgv esperada)
    {
        SetupMedicamentos();

        var result = await new CreateMedicamentoCommandHandler(_dbContextMock.Object).Handle(
            new CreateMedicamentoCommand("COD-001", "Paracetamol", Lab.Id, Und.Id, CondicionVenta.VentaLibreOTC, 15m, pedida), CancellationToken.None);

        _ = result.IsSuccess.Should().BeTrue();
        _ = _medicamentosAgregados.Should().ContainSingle().Which.AfectacionIgv.Should().Be(esperada);
    }

    [Fact]
    public async Task Handle_UpdateMedicamentoWithoutAffectation_KeepsTheStoredOne()
    {
        var medicamento = Medicamento.Create("COD-001", "Viejo", Lab.Id, Und.Id, CondicionVenta.VentaLibreOTC, 10m, AfectacionIgv.Exonerado).Value!;
        SetupMedicamentos(medicamento);

        var result = await new UpdateMedicamentoCommandHandler(_dbContextMock.Object).Handle(
            new UpdateMedicamentoCommand(medicamento.Id, "COD-001", "Nuevo", Lab.Id, Und.Id, CondicionVenta.VentaLibreOTC, 12m), CancellationToken.None);

        _ = result.IsSuccess.Should().BeTrue();
        _ = medicamento.AfectacionIgv.Should().Be(AfectacionIgv.Exonerado);
    }

    [Fact]
    public async Task Handle_UpdateMedicamentoWithAffectation_ChangesIt()
    {
        var medicamento = Medicamento.Create("COD-001", "Viejo", Lab.Id, Und.Id, CondicionVenta.VentaLibreOTC, 10m).Value!;
        SetupMedicamentos(medicamento);

        _ = await new UpdateMedicamentoCommandHandler(_dbContextMock.Object).Handle(
            new UpdateMedicamentoCommand(medicamento.Id, "COD-001", "Nuevo", Lab.Id, Und.Id, CondicionVenta.VentaLibreOTC, 12m, AfectacionIgv.Inafecto), CancellationToken.None);

        _ = medicamento.AfectacionIgv.Should().Be(AfectacionIgv.Inafecto);
    }

    [Fact]
    public void Validate_MedicamentoAffectationOutOfRange_Fails()
    {
        _ = new CreateMedicamentoCommandValidator()
            .TestValidate(new CreateMedicamentoCommand("COD-001", "Paracetamol", Lab.Id, Und.Id, CondicionVenta.VentaLibreOTC, 15m, (AfectacionIgv)9))
            .ShouldHaveValidationErrorFor(x => x.AfectacionIgv);
        _ = new UpdateMedicamentoCommandValidator()
            .TestValidate(new UpdateMedicamentoCommand(Guid.NewGuid(), "COD-001", "Paracetamol", Lab.Id, Und.Id, CondicionVenta.VentaLibreOTC, 15m, (AfectacionIgv)9))
            .ShouldHaveValidationErrorFor(x => x.AfectacionIgv);
    }

    [Fact]
    public void Validate_MedicamentoWithoutAffectation_HasNoAffectationError() =>
        new CreateMedicamentoCommandValidator()
            .TestValidate(new CreateMedicamentoCommand("COD-001", "Paracetamol", Lab.Id, Und.Id, CondicionVenta.VentaLibreOTC, 15m))
            .ShouldNotHaveValidationErrorFor(x => x.AfectacionIgv);

    [Theory]
    [InlineData(null, AfectacionIgv.Gravado)]
    [InlineData(AfectacionIgv.Inafecto, AfectacionIgv.Inafecto)]
    public async Task Handle_CreateServicio_StoresTheAffectationOrGravado(AfectacionIgv? pedida, AfectacionIgv esperada)
    {
        SetupServicios();

        var result = await new CreateServicioCatalogoCommandHandler(_dbContextMock.Object).Handle(new CreateServicioCatalogoCommand("Inyectable", 5m, AfectacionIgv: pedida), CancellationToken.None);

        _ = result.IsSuccess.Should().BeTrue();
        _ = _serviciosAgregados.Should().ContainSingle().Which.AfectacionIgv.Should().Be(esperada);
    }

    [Fact]
    public async Task Handle_UpdateServicioWithoutAffectation_KeepsTheStoredOne()
    {
        var servicio = ServicioCatalogo.Create("Inyectable", 5m, afectacionIgv: AfectacionIgv.Exonerado).Value!;
        SetupServicios(servicio);

        var result = await new UpdateServicioCatalogoCommandHandler(_dbContextMock.Object).Handle(new UpdateServicioCatalogoCommand(servicio.Id, "Inyectable", 6m), CancellationToken.None);

        _ = result.IsSuccess.Should().BeTrue();
        _ = servicio.AfectacionIgv.Should().Be(AfectacionIgv.Exonerado);
        _ = servicio.Precio.Should().Be(6m);
    }

    [Fact]
    public void Validate_ServicioAffectationOutOfRange_Fails()
    {
        _ = new CreateServicioCatalogoCommandValidator().TestValidate(new CreateServicioCatalogoCommand("Inyectable", 5m, AfectacionIgv: (AfectacionIgv)7))
            .ShouldHaveValidationErrorFor(x => x.AfectacionIgv);
        _ = new UpdateServicioCatalogoCommandValidator().TestValidate(new UpdateServicioCatalogoCommand(Guid.NewGuid(), "Inyectable", 5m, AfectacionIgv: (AfectacionIgv)7))
            .ShouldHaveValidationErrorFor(x => x.AfectacionIgv);
    }
}
