using FluentAssertions;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;

namespace SOFIA.UnitTests.SeriesFiscales.Domain;

public class SunatComprobanteEmitidoTests
{
    private static SunatComprobanteEmitido NoEnviado() =>
        SunatComprobanteEmitido.Create(
            Guid.NewGuid(), Guid.NewGuid(), 1,
            TipoDocumentoIdentidad.Dni, "45781236", "Juan Perez",
            84.75m, 0, 15.25m, 100m,
            null, EstadoComprobanteSunat.NoEnviado, null, null, null).Value!;

    [Fact]
    public void Create_ShouldKeepTheNotSentStatus_WithoutSunatArtifacts()
    {
        var comprobante = NoEnviado();

        _ = comprobante.EstadoAceptacion.Should().Be(EstadoComprobanteSunat.NoEnviado);
        _ = comprobante.HashFirmaDigital.Should().BeNull();
        _ = comprobante.RutaArchivoXml.Should().BeNull();
        _ = comprobante.RutaArchivoCdr.Should().BeNull();
        _ = comprobante.UrlPublicaVerificacion.Should().BeNull();
    }

    [Fact]
    public void Create_ShouldKeepTheIssuer_AndRejectIssuerDataThatDoesNotFit()
    {
        var ok = SunatComprobanteEmitido.Create(
            Guid.NewGuid(), Guid.NewGuid(), 1,
            TipoDocumentoIdentidad.Dni, "45781236", "Juan Perez",
            84.75m, 0, 15.25m, 100m,
            null, EstadoComprobanteSunat.NoEnviado, null, null, null,
            emisorRazonSocial: "Botica Sofia SAC", emisorRuc: "20123456789", emisorDireccion: "Av. Peru 1");
        var tooLong = SunatComprobanteEmitido.Create(
            Guid.NewGuid(), Guid.NewGuid(), 1,
            TipoDocumentoIdentidad.Dni, "45781236", "Juan Perez",
            84.75m, 0, 15.25m, 100m,
            null, EstadoComprobanteSunat.NoEnviado, null, null, null,
            emisorRazonSocial: new string('x', SunatComprobanteEmitido.EmisorRazonSocialMaxLength + 1));

        _ = ok.Value!.EmisorRazonSocial.Should().Be("Botica Sofia SAC");
        _ = ok.Value.EmisorRuc.Should().Be("20123456789");
        _ = ok.Value.EmisorDireccion.Should().Be("Av. Peru 1");
        _ = tooLong.IsFailure.Should().BeTrue();
        _ = tooLong.Error.Code.Should().Be("SunatComprobanteEmitido.Emisor");
    }

    [Fact]
    public void Anular_ShouldMarkTheDocumentAsVoided()
    {
        var comprobante = NoEnviado();

        var result = comprobante.Anular();

        _ = result.IsSuccess.Should().BeTrue();
        _ = comprobante.EstadoAceptacion.Should().Be(EstadoComprobanteSunat.Anulado);
    }

    [Fact]
    public void Anular_ShouldFail_WhenTheDocumentIsAlreadyVoided()
    {
        var comprobante = NoEnviado();
        _ = comprobante.Anular();

        var result = comprobante.Anular();

        _ = result.IsFailure.Should().BeTrue();
        _ = result.Error.Code.Should().Be("SunatComprobanteEmitido.YaAnulado");
        _ = comprobante.EstadoAceptacion.Should().Be(EstadoComprobanteSunat.Anulado);
    }

    [Fact]
    public void RegistrarRespuestaSunat_Accepted_StoresTheDeclaredAmounts()
    {
        var comprobante = NoEnviado();

        var result = comprobante.RegistrarRespuestaSunat("digest", EstadoComprobanteSunat.Aceptado, "/xml", "/cdr", 50m, 30m, 12m, 9m);

        _ = result.IsSuccess.Should().BeTrue();
        _ = comprobante.EstadoAceptacion.Should().Be(EstadoComprobanteSunat.Aceptado);
        _ = comprobante.HashFirmaDigital.Should().Be("digest");
        _ = comprobante.MontoGravadoIgv.Should().Be(50m);
        _ = comprobante.MontoExonerado.Should().Be(30m);
        _ = comprobante.MontoInafecto.Should().Be(12m);
        _ = comprobante.MontoTotalIgv.Should().Be(9m);
        _ = comprobante.MontoTotalVenta.Should().Be(100m);
    }

    [Fact]
    public void RegistrarRespuestaSunat_LocallyVoided_StaysVoided()
    {
        var comprobante = NoEnviado();
        _ = comprobante.Anular();

        var result = comprobante.RegistrarRespuestaSunat("digest", EstadoComprobanteSunat.Aceptado, null, null, 84.75m, 0, 0, 15.25m);

        _ = result.IsSuccess.Should().BeTrue();
        _ = comprobante.EstadoAceptacion.Should().Be(EstadoComprobanteSunat.Anulado);
    }

    [Fact]
    public void RegistrarRespuestaSunat_NegativeAmount_FailsWithoutChanges()
    {
        var comprobante = NoEnviado();

        var result = comprobante.RegistrarRespuestaSunat(null, EstadoComprobanteSunat.Aceptado, null, null, 1m, 0, -1m, 0);

        _ = result.Error.Code.Should().Be("SunatComprobanteEmitido.MontoInafecto");
        _ = comprobante.EstadoAceptacion.Should().Be(EstadoComprobanteSunat.NoEnviado);
        _ = comprobante.MontoGravadoIgv.Should().Be(84.75m);
    }

    [Fact]
    public void EstadoComprobanteSunat_ShouldFitTheVarchar20Column() =>
        _ = new[] { EstadoComprobanteSunat.NoEnviado, EstadoComprobanteSunat.Aceptado, EstadoComprobanteSunat.Rechazado, EstadoComprobanteSunat.Anulado }
            .Should().OnlyContain(e => e.Length <= 20);
}
