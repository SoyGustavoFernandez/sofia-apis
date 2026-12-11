using FluentAssertions;
using MockQueryable.Moq;
using Moq;
using SOFIA.Application.Common.Excel;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Proveedores.Queries.PreviewImportProveedores;
using SOFIA.Domain.Entities;

namespace SOFIA.UnitTests.Proveedores.Queries.PreviewImportProveedores;

public class PreviewImportProveedoresQueryHandlerTests
{
    private readonly Mock<IApplicationDbContext> _dbContextMock = new();
    private readonly PreviewImportProveedoresQueryHandler _handler;

    public PreviewImportProveedoresQueryHandlerTests()
    {
        var existente = ProveedorDistribuidor.Create("Drogueria Sur", "20100000001", null, null, 90m).Value!;
        _ = _dbContextMock.Setup(c => c.Proveedores).Returns(new List<ProveedorDistribuidor> { existente }.BuildMockDbSet().Object);
        _handler = new PreviewImportProveedoresQueryHandler(_dbContextMock.Object);
    }

    private static ExcelRow Row(int number, string razon, string taxId) =>
        new(number, new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["RazonSocial"] = razon,
            ["TaxId"] = taxId,
            ["TasaCumplimiento"] = "95",
        });

    private async Task<List<PreviewRowResult>> Preview(params ExcelRow[] rows) =>
        (await _handler.Handle(new PreviewImportProveedoresQuery([.. rows]), CancellationToken.None)).Rows;

    [Fact]
    public async Task Handle_ShouldFlagDuplicate_WhenTheCompanyNameAlreadyExists()
    {
        var rows = await Preview(Row(1, "DROGUERIA SUR", "20100000002"));

        _ = rows[0].Errors.Should().Contain(e => e.Code == "duplicate" && e.Field == "razonSocial");
    }

    [Fact]
    public async Task Handle_ShouldFlagDuplicateInFile_WhenTheFileRepeatsTheCompanyName()
    {
        var rows = await Preview(Row(1, "Nueva Distribuidora", "20100000003"), Row(2, "nueva distribuidora", "20100000004"));

        _ = rows.Should().OnlyContain(r => r.Errors.Any(e => e.Code == "duplicate-in-file" && e.Field == "razonSocial"));
    }

    [Fact]
    public async Task Handle_ShouldAcceptARowWithANewNameAndRuc()
    {
        var rows = await Preview(Row(1, "Nueva Distribuidora", "20100000003"));

        _ = rows[0].IsValid.Should().BeTrue();
    }
}
