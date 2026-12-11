using FluentAssertions;
using MockQueryable.Moq;
using Moq;
using SOFIA.Application.Common.Excel;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Laboratorios.Queries.PreviewImportLaboratorios;
using SOFIA.Domain.Entities;

namespace SOFIA.UnitTests.Laboratorios.Queries.PreviewImportLaboratorios;

public class PreviewImportLaboratoriosQueryHandlerTests
{
    private readonly Mock<IApplicationDbContext> _dbContextMock = new();
    private readonly PreviewImportLaboratoriosQueryHandler _handler;

    public PreviewImportLaboratoriosQueryHandlerTests()
    {
        _ = _dbContextMock.Setup(c => c.Laboratorios).Returns(new List<Laboratorio> { Laboratorio.Create("Bayer", "BAY-01").Value! }.BuildMockDbSet().Object);
        _handler = new PreviewImportLaboratoriosQueryHandler(_dbContextMock.Object);
    }

    private static ExcelRow Row(int number, string? nombre, string? codigo) =>
        new(number, new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase) { ["NombreCompania"] = nombre, ["CodigoIdentificador"] = codigo });

    private async Task<List<PreviewRowResult>> Preview(params ExcelRow[] rows) =>
        (await _handler.Handle(new PreviewImportLaboratoriosQuery([.. rows]), CancellationToken.None)).Rows;

    [Fact]
    public async Task Handle_ShouldFlagDuplicate_WhenTheCodeAlreadyExists()
    {
        var rows = await Preview(Row(1, "Pfizer", "bay-01"));

        _ = rows[0].Errors.Should().Contain(e => e.Code == "duplicate" && e.Field == "codigoIdentificador");
    }

    [Fact]
    public async Task Handle_ShouldFlagDuplicateInFile_WhenTheFileRepeatsTheCode()
    {
        var rows = await Preview(Row(1, "Pfizer", "PF-1"), Row(2, "Roche", "pf-1"));

        _ = rows.Should().OnlyContain(r => r.Errors.Any(e => e.Code == "duplicate-in-file" && e.Field == "codigoIdentificador"));
    }

    [Fact]
    public async Task Handle_ShouldIgnoreEmptyCodes()
    {
        var rows = await Preview(Row(1, "Pfizer", ""), Row(2, "Roche", null), Row(3, "Abbott", "  "));

        _ = rows.Should().OnlyContain(r => r.IsValid);
    }
}
