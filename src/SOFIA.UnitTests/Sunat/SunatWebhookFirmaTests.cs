using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using SOFIA.Application.Sunat;

namespace SOFIA.UnitTests.Sunat;

public class SunatWebhookFirmaTests
{
    private readonly string _secreto = SunatTestData.Secreto();
    private readonly byte[] _cuerpo = Encoding.UTF8.GetBytes(/*lang=json,strict*/ """{"eventId":"1","data":{"externalId":"x"}}""");
    private readonly DateTimeOffset _ahora = DateTimeOffset.UtcNow;

    // Same algorithm the billing API uses to sign its deliveries
    public static string Firmar(string secreto, byte[] cuerpo, DateTimeOffset instante)
    {
        var t = instante.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        byte[] datos = [.. Encoding.UTF8.GetBytes(t + "."), .. cuerpo];
        return $"t={t},v1={Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secreto), datos))}";
    }

    [Fact]
    public void EsValida_SignatureOfTheApi_ReturnsTrue() =>
        SunatWebhookFirma.EsValida(Firmar(_secreto, _cuerpo, _ahora), _secreto, _cuerpo, _ahora).Should().BeTrue();

    [Fact]
    public void EsValida_OtherSecret_ReturnsFalse() =>
        SunatWebhookFirma.EsValida(Firmar(SunatTestData.Secreto(), _cuerpo, _ahora), _secreto, _cuerpo, _ahora).Should().BeFalse();

    [Fact]
    public void EsValida_TamperedBody_ReturnsFalse()
    {
        var firma = Firmar(_secreto, _cuerpo, _ahora);
        byte[] alterado = [.. _cuerpo, (byte)' '];

        _ = SunatWebhookFirma.EsValida(firma, _secreto, alterado, _ahora).Should().BeFalse();
    }

    [Theory]
    [InlineData(-301)]
    [InlineData(301)]
    public void EsValida_TimestampOutsideTolerance_ReturnsFalse(int segundos) =>
        SunatWebhookFirma.EsValida(Firmar(_secreto, _cuerpo, _ahora.AddSeconds(segundos)), _secreto, _cuerpo, _ahora).Should().BeFalse();

    [Theory]
    [InlineData(-300)]
    [InlineData(300)]
    public void EsValida_TimestampAtTheTolerance_ReturnsTrue(int segundos) =>
        SunatWebhookFirma.EsValida(Firmar(_secreto, _cuerpo, _ahora.AddSeconds(segundos)), _secreto, _cuerpo, _ahora).Should().BeTrue();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("v1=abc,t=1")]
    [InlineData("t=abc,v1=abc")]
    [InlineData("t=-1,v1=abc")]
    [InlineData("t=1")]
    public void EsValida_MalformedHeader_ReturnsFalse(string? header) =>
        SunatWebhookFirma.EsValida(header, _secreto, _cuerpo, _ahora).Should().BeFalse();

    [Fact]
    public void EsValida_UppercaseHex_ReturnsFalse()
    {
        var firma = Firmar(_secreto, _cuerpo, _ahora);
        var partes = firma.Split(",v1=");

        _ = SunatWebhookFirma.EsValida($"{partes[0]},v1={partes[1].ToUpperInvariant()}", _secreto, _cuerpo, _ahora).Should().BeFalse();
    }

    [Fact]
    public void EsValida_EmptySecret_ReturnsFalse() =>
        SunatWebhookFirma.EsValida(Firmar(string.Empty, _cuerpo, _ahora), string.Empty, _cuerpo, _ahora).Should().BeFalse();
}
