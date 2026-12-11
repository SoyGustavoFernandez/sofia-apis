using FluentAssertions;
using MockQueryable.Moq;
using Moq;
using SOFIA.Application.Common.Excel;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.IngredientesActivos.Queries.PreviewImportIngredientesActivos;
using SOFIA.Domain.Entities;

namespace SOFIA.UnitTests.IngredientesActivos.Queries.PreviewImportIngredientesActivos;

public class PreviewImportIngredientesActivosQueryHandlerTests
{
    private readonly Mock<IApplicationDbContext> _dbContextMock = new();
    private readonly PreviewImportIngredientesActivosQueryHandler _handler;

    public PreviewImportIngredientesActivosQueryHandlerTests()
    {
        _ = _dbContextMock.Setup(c => c.IngredientesActivos).Returns(new List<IngredienteActivo> { IngredienteActivo.Create("Paracetamol", "N02BE01").Value! }.BuildMockDbSet().Object);
        _handler = new PreviewImportIngredientesActivosQueryHandler(_dbContextMock.Object);
    }

    private static ExcelRow Row(int number, string? dci, string? atc) =>
        new(number, new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase) { ["DenominacionDci"] = dci, ["CodigoAtc"] = atc });

    private async Task<List<PreviewRowResult>> Preview(params ExcelRow[] rows) =>
        (await _handler.Handle(new PreviewImportIngredientesActivosQuery([.. rows]), CancellationToken.None)).Rows;

    [Fact]
    public async Task Handle_ShouldFlagDuplicate_WhenTheDciAlreadyExists()
    {
        var rows = await Preview(Row(1, "paracetamol", "OTRO-01"));

        _ = rows[0].Errors.Should().Contain(e => e.Code == "duplicate" && e.Field == "denominacionDci");
    }

    [Fact]
    public async Task Handle_ShouldFlagDuplicateInFile_WhenTheFileRepeatsTheDci()
    {
        var rows = await Preview(Row(1, "Ibuprofeno", "M01AE01"), Row(2, "IBUPROFENO", "M01AE02"));

        _ = rows.Should().OnlyContain(r => r.Errors.Any(e => e.Code == "duplicate-in-file" && e.Field == "denominacionDci"));
    }

    [Fact]
    public async Task Handle_ShouldAcceptARepeatedAtcCode_WhenTheDciIsDifferent()
    {
        var rows = await Preview(Row(1, "Ibuprofeno", "N02BE01"));

        _ = rows[0].IsValid.Should().BeTrue("the save only rejects a repeated DCI, never a repeated ATC code");
    }
}
