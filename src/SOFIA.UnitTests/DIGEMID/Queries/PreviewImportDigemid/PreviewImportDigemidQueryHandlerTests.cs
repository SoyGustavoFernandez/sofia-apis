using FluentAssertions;
using MockQueryable.Moq;
using Moq;
using SOFIA.Application.Common.Excel;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.DIGEMID.Queries.PreviewImportDigemid;
using SOFIA.Domain.Entities;

namespace SOFIA.UnitTests.DIGEMID.Queries.PreviewImportDigemid;

public class PreviewImportDigemidQueryHandlerTests
{
    private readonly Mock<IApplicationDbContext> _dbContextMock = new();
    private readonly PreviewImportDigemidQueryHandler _handler;

    public PreviewImportDigemidQueryHandlerTests()
    {
        _ = _dbContextMock.Setup(c => c.DigemidCatalogoProductos).Returns(new List<DigemidCatalogoProducto>().BuildMockDbSet().Object);
        _handler = new PreviewImportDigemidQueryHandler(_dbContextMock.Object);
    }

    private static ExcelRow Row(string codProd = "COD-1", string titular = "Bayer") =>
        new(1, new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["CodProd"] = codProd,
            ["NomProd"] = "Paracetamol 500 mg",
            ["Estado"] = "Activo",
            ["Titular"] = titular,
        });

    private async Task<PreviewRowResult> Preview(ExcelRow row) =>
        (await _handler.Handle(new PreviewImportDigemidQuery([row]), CancellationToken.None)).Rows.Single();

    [Fact]
    public async Task Handle_ShouldAcceptARowWithinTheColumnLimits()
    {
        var row = await Preview(Row());

        _ = row.IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task Handle_ShouldFlagMaxLength_WhenTheCodeExceedsTheColumn()
    {
        var row = await Preview(Row(codProd: new string('A', 21)));

        _ = row.Errors.Should().Contain(e => e.Code == "max-length" && e.Field == "codProd");
    }

    [Fact]
    public async Task Handle_ShouldFlagMaxLength_WhenTheOwnerExceedsTheColumn()
    {
        var row = await Preview(Row(titular: new string('T', 256)));

        _ = row.Errors.Should().Contain(e => e.Code == "max-length" && e.Field == "titular");
    }
}
