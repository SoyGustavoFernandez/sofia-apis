using FluentAssertions;
using SOFIA.Application.Sunat;
using SOFIA.Application.Ventas.Common;
using SOFIA.Domain.Enums;

namespace SOFIA.UnitTests.Sunat;

public class SunatReglasTests
{
    [Fact]
    public void EsValido_RucWithCorrectCheckDigit_ReturnsTrue()
    {
        _ = SunatRuc.EsValido(SunatTestData.RucValido()).Should().BeTrue();
        _ = SunatRuc.EsValido(SunatTestData.RucValido("10")).Should().BeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("2010007097")]
    [InlineData("201000709701")]
    [InlineData("2010007097A")]
    [InlineData(" 2010007097")]
    public void EsValido_MalformedRuc_ReturnsFalse(string? ruc) => SunatRuc.EsValido(ruc).Should().BeFalse();

    [Fact]
    public void EsValido_RucWithWrongCheckDigit_ReturnsFalse() => SunatRuc.EsValido(SunatTestData.RucConDigitoErrado()).Should().BeFalse();

    [Theory]
    [InlineData(null, "45781236", true)]
    [InlineData("-", "45781236", true)]
    [InlineData("1", "00000000", true)]
    [InlineData("1", "0-0", true)]
    [InlineData("1", "", true)]
    [InlineData("1", "1234567890123456", true)]
    [InlineData("1", "4578 1236", true)]
    [InlineData("1", "4578123", true)]
    [InlineData("1", "457812361", true)]
    [InlineData("1", "4578123A", true)]
    [InlineData("6", "2010007097", true)]
    [InlineData("9", "45781236", true)]
    [InlineData("A", "AB-1234", true)]
    [InlineData("4", "AB 1234", true)]
    [InlineData("1", "45781236", false)]
    [InlineData("7", "AB-1234", false)]
    [InlineData("4", "CE001234", false)]
    [InlineData("0", "X-1", false)]
    public void EsAnonimo_DocumentShapes_MatchTheBillingApiRule(string? tipo, string? numero, bool esperado) =>
        SunatClientes.EsAnonimo(tipo, numero).Should().Be(esperado);

    [Fact]
    public void EsAnonimo_RucWithWrongCheckDigit_IsAnonymous() =>
        SunatClientes.EsAnonimo(TipoDocumentoIdentidad.Ruc, SunatTestData.RucConDigitoErrado()).Should().BeTrue();

    [Fact]
    public void EsAnonimo_RucWithCorrectCheckDigit_IsIdentified() =>
        SunatClientes.EsAnonimo(TipoDocumentoIdentidad.Ruc, SunatTestData.RucValido("10")).Should().BeFalse();

    [Theory]
    [InlineData(700, false)]
    [InlineData(700.004, false)]
    [InlineData(700.005, true)]
    [InlineData(700.01, true)]
    public void RequiereIdentificacion_TotalAroundTheLimit_RoundsBeforeComparing(decimal total, bool esperado) =>
        SunatClientes.RequiereIdentificacion(total).Should().Be(esperado);

    [Fact]
    public void Linea_TextWithBreaksAndControls_BecomesOneTrimmedLine() =>
        SunatTexto.Linea(" Av.\r\nLima\t123" + (char)0x2028 + " ", 100).Should().Be("Av.  Lima 123");

    [Fact]
    public void Linea_BlankValue_UsesTheFallback() => SunatTexto.Linea("  \n ", 50, "PRINCIPAL").Should().Be("PRINCIPAL");

    [Fact]
    public void Linea_LongValue_IsCutWithoutSplittingASurrogatePair()
    {
        var texto = new string('a', 9) + "\U0001F600";

        _ = SunatTexto.Linea(texto, 10).Should().Be(new string('a', 9));
    }

    [Fact]
    public void Linea_ShortValueWithMinimum_IsPadded() => SunatTexto.Linea("AB", 100, minimo: 3).Should().Be("AB.");

    [Fact]
    public void Lima_UtcInstant_IsShiftedFiveHoursAndTruncatedToSeconds()
    {
        var (fecha, hora) = SunatFechas.Lima(new DateTime(2026, 12, 4, 3, 15, 42, 900, DateTimeKind.Utc));

        _ = fecha.Should().Be(new DateOnly(2026, 12, 3));
        _ = hora.Should().Be(new TimeOnly(22, 15, 42));
    }

    [Theory]
    [InlineData("01", true)]
    [InlineData("06", true)]
    [InlineData("07", true)]
    [InlineData("10", true)]
    [InlineData("04", false)]
    [InlineData("11", false)]
    [InlineData("13", false)]
    [InlineData(null, false)]
    public void EsValido_CreditNoteReason_OnlyCatalogReasonsWithLines(string? motivo, bool esperado) =>
        SunatMotivosNotaCredito.EsValido(motivo).Should().Be(esperado);

    [Fact]
    public void Desglosar_OnlyTaxedLines_SplitsIgvFromTheTotal()
    {
        var montos = MontosComprobante.Desglosar([(AfectacionIgv.Gravado, 118m)], 118m);

        _ = montos.Should().Be(new MontosComprobante(100m, 0m, 0m, 18m));
    }

    [Fact]
    public void Desglosar_MixedAffectation_KeepsExemptAndUnaffectedApartWithoutIgv()
    {
        var montos = MontosComprobante.Desglosar([(AfectacionIgv.Gravado, 118m), (AfectacionIgv.Exonerado, 20m), (AfectacionIgv.Inafecto, 12.5m)], 150.5m);

        _ = montos.Should().Be(new MontosComprobante(100m, 20m, 12.5m, 18m));
        _ = (montos.Gravado + montos.Exonerado + montos.Inafecto + montos.Igv).Should().Be(150.5m);
    }

    [Fact]
    public void Desglosar_NoTaxedLines_HasNoIgv()
    {
        var montos = MontosComprobante.Desglosar([(AfectacionIgv.Exonerado, 30m)], 30m);

        _ = montos.Should().Be(new MontosComprobante(0m, 30m, 0m, 0m));
    }

    [Fact]
    public void Desglosar_ExemptRoundingAboveTheTotal_NeverMakesTheTaxedPartNegative()
    {
        var montos = MontosComprobante.Desglosar([(AfectacionIgv.Exonerado, 10.005m)], 10m);

        _ = montos.Gravado.Should().Be(0m);
        _ = montos.Igv.Should().Be(0m);
    }
}
