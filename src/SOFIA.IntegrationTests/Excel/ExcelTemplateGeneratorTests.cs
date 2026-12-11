using ClosedXML.Excel;
using SOFIA.Infrastructure.Excel;

namespace SOFIA.IntegrationTests.Excel;

public class ExcelTemplateGeneratorTests
{
    private static IXLCell GenerateSingleCell(object? value)
    {
        var bytes = ExcelTemplateGenerator.GenerateReport(["Columna"], [[value]]);
        var workbook = new XLWorkbook(new MemoryStream(bytes));
        return workbook.Worksheet("Data").Cell(2, 1);
    }

    [Theory]
    [InlineData("=1+1")]
    [InlineData("+1")]
    [InlineData("-1")]
    [InlineData("@SUM(A1)")]
    public void GenerateReport_ShouldQuotePrefixText_WhenValueStartsWithFormulaCharacter(string value)
    {
        var cell = GenerateSingleCell(value);

        _ = cell.DataType.Should().Be(XLDataType.Text);
        _ = cell.HasFormula.Should().BeFalse();
        _ = cell.Style.IncludeQuotePrefix.Should().BeTrue();
    }

    [Fact]
    public void GenerateReport_ShouldNotQuotePrefix_WhenTextIsPlain()
    {
        var cell = GenerateSingleCell("Paracetamol");

        _ = cell.Style.IncludeQuotePrefix.Should().BeFalse();
    }

    [Fact]
    public void GenerateReport_ShouldKeepNegativeNumbersAsNumbers()
    {
        var cell = GenerateSingleCell(-5);

        _ = cell.DataType.Should().Be(XLDataType.Number);
        _ = cell.Style.IncludeQuotePrefix.Should().BeFalse();
    }
}
