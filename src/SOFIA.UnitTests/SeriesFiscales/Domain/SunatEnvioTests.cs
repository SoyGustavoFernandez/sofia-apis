using FluentAssertions;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;

namespace SOFIA.UnitTests.SeriesFiscales.Domain;

public class SunatEnvioTests
{
    private static SunatEnvio Nuevo() =>
        SunatEnvio.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid().ToString(), "api/v1/documents/invoices", /*lang=json,strict*/ "{\"a\":1}", "03", "B001", 7).Value!;

    private static SunatEnvio En(EstadoEnvioSunat estado)
    {
        var envio = Nuevo();
        switch (estado)
        {
            case EstadoEnvioSunat.Pendiente:
                break;
            case EstadoEnvioSunat.BajaEnCurso:
                _ = envio.Registrar(EstadoEnvioSunat.Aceptado, Guid.NewGuid(), null);
                _ = envio.SolicitarBaja();
                break;
            case EstadoEnvioSunat.EnProceso:
            case EstadoEnvioSunat.Aceptado:
            case EstadoEnvioSunat.Observado:
            case EstadoEnvioSunat.Rechazado:
            case EstadoEnvioSunat.Fallido:
            case EstadoEnvioSunat.DadoDeBaja:
            default:
                _ = envio.Registrar(estado, Guid.NewGuid(), null);
                break;
        }

        return envio;
    }

    [Fact]
    public void Create_ValidData_StartsPendingAndDue()
    {
        var empresaId = Guid.NewGuid();

        var envio = SunatEnvio.Create(empresaId, Guid.NewGuid(), "venta-1", "api/v1/documents/invoices", "{}", "01", "F001", 1).Value!;

        _ = envio.TenantId.Should().Be(empresaId);
        _ = envio.Estado.Should().Be(EstadoEnvioSunat.Pendiente);
        _ = envio.EstaEnCola.Should().BeTrue();
        _ = envio.RequiereEmision.Should().BeTrue();
        _ = envio.ProximoIntentoUtc.Should().BeOnOrBefore(DateTime.UtcNow);
    }

    [Theory]
    [InlineData("", "03", "B001", 1, "SunatEnvio.ExternalId.Invalido")]
    [InlineData("id", "3", "B001", 1, "SunatEnvio.Numeracion.Invalida")]
    [InlineData("id", "03", "B01", 1, "SunatEnvio.Numeracion.Invalida")]
    [InlineData("id", "03", "B001", 0, "SunatEnvio.Numeracion.Invalida")]
    public void Create_InvalidData_Fails(string externalId, string tipo, string serie, int numero, string codigo)
    {
        var result = SunatEnvio.Create(Guid.NewGuid(), Guid.NewGuid(), externalId, "ruta", "{}", tipo, serie, numero);

        _ = result.Error.Code.Should().Be(codigo);
    }

    [Theory]
    [InlineData(EstadoEnvioSunat.EnProceso)]
    [InlineData(EstadoEnvioSunat.Aceptado)]
    [InlineData(EstadoEnvioSunat.Observado)]
    [InlineData(EstadoEnvioSunat.Rechazado)]
    [InlineData(EstadoEnvioSunat.Fallido)]
    [InlineData(EstadoEnvioSunat.DadoDeBaja)]
    public void Registrar_FromPending_MovesToTheAnsweredState(EstadoEnvioSunat estado)
    {
        var envio = Nuevo();
        var documentoId = Guid.NewGuid();

        var result = envio.Registrar(estado, documentoId, "0");

        _ = result.IsSuccess.Should().BeTrue();
        _ = envio.Estado.Should().Be(estado);
        _ = envio.DocumentoApiId.Should().Be(documentoId);
        _ = envio.SentAtUtc.Should().NotBeNull();
        _ = envio.AcceptedAtUtc.HasValue.Should().Be(estado is EstadoEnvioSunat.Aceptado or EstadoEnvioSunat.Observado);
    }

    [Theory]
    [InlineData(EstadoEnvioSunat.Rechazado)]
    [InlineData(EstadoEnvioSunat.DadoDeBaja)]
    [InlineData(EstadoEnvioSunat.Fallido)]
    [InlineData(EstadoEnvioSunat.Aceptado)]
    [InlineData(EstadoEnvioSunat.Observado)]
    public void Registrar_SettledDelivery_IsNotReprocessed(EstadoEnvioSunat estado)
    {
        var envio = En(estado);
        var proximo = envio.ProximoIntentoUtc;

        var registrar = envio.Registrar(EstadoEnvioSunat.EnProceso, null, null);
        var reintentar = envio.Reintentar("X");
        envio.Despertar();

        _ = registrar.Error.Code.Should().Be("SunatEnvio.Estado.TransicionInvalida");
        _ = reintentar.IsFailure.Should().BeTrue();
        _ = envio.Estado.Should().Be(estado);
        _ = envio.ProximoIntentoUtc.Should().Be(proximo);
    }

    [Fact]
    public void Reintentar_Transient_BacksOffAndKeepsTheCumulativeCounter()
    {
        var envio = Nuevo();

        _ = envio.Reintentar("a");
        _ = envio.Reintentar("b");

        _ = envio.Estado.Should().Be(EstadoEnvioSunat.Pendiente);
        _ = envio.Intentos.Should().Be(2);
        _ = envio.ProximoIntentoUtc.Should().BeCloseTo(DateTime.UtcNow.AddSeconds(60), TimeSpan.FromSeconds(5));

        _ = envio.Registrar(EstadoEnvioSunat.EnProceso, Guid.NewGuid(), null);

        _ = envio.Intentos.Should().Be(0);
        _ = envio.IntentosTotales.Should().Be(3);
        _ = envio.RequiereEmision.Should().BeFalse();
    }

    [Fact]
    public void Reintentar_ManyAttempts_IsCappedAtTwoHours()
    {
        var envio = Nuevo();

        for (var i = 0; i < 30; i++)
        {
            _ = envio.Reintentar(new string('x', 200));
        }

        _ = envio.ProximoIntentoUtc.Should().BeCloseTo(DateTime.UtcNow.AddHours(2), TimeSpan.FromSeconds(5));
        _ = envio.UltimoCodigo.Should().HaveLength(SunatEnvio.CodigoMaxLength);
    }

    [Theory]
    [InlineData(EstadoEnvioSunat.Aceptado)]
    [InlineData(EstadoEnvioSunat.Observado)]
    public void SolicitarBaja_AcceptedDocument_QueuesTheVoid(EstadoEnvioSunat estado)
    {
        var envio = En(estado);

        var result = envio.SolicitarBaja();

        _ = result.IsSuccess.Should().BeTrue();
        _ = envio.Estado.Should().Be(EstadoEnvioSunat.BajaEnCurso);
        _ = envio.EsBaja.Should().BeTrue();
        _ = envio.RequiereEmision.Should().BeFalse();
    }

    [Theory]
    [InlineData(EstadoEnvioSunat.Pendiente)]
    [InlineData(EstadoEnvioSunat.Rechazado)]
    [InlineData(EstadoEnvioSunat.DadoDeBaja)]
    public void SolicitarBaja_NotAccepted_Fails(EstadoEnvioSunat estado) =>
        _ = En(estado).SolicitarBaja().IsFailure.Should().BeTrue();

    [Fact]
    public void Registrar_VoidInProgress_OnlyEndsVoidedOrFailed()
    {
        var envio = En(EstadoEnvioSunat.BajaEnCurso);

        _ = envio.Registrar(EstadoEnvioSunat.Aceptado, null, null).IsFailure.Should().BeTrue();
        _ = envio.Registrar(EstadoEnvioSunat.DadoDeBaja, null, null).IsSuccess.Should().BeTrue();
        _ = envio.EstaCerrado.Should().BeTrue();
    }

    [Fact]
    public void ReintentarManualmente_FailedBeforeReachingTheApi_AllowsRebuildingWithTheSameExternalId()
    {
        var envio = Nuevo();
        var externalId = envio.ExternalId;
        _ = envio.Registrar(EstadoEnvioSunat.Fallido, null, "Document.Customer.Required");

        var result = envio.ReintentarManualmente();

        _ = result.Value.Should().BeTrue();
        _ = envio.Estado.Should().Be(EstadoEnvioSunat.Pendiente);
        _ = envio.UltimoCodigo.Should().BeNull();
        _ = envio.ActualizarPayload("api/v1/documents/invoices", /*lang=json,strict*/ "{\"a\":2}").IsSuccess.Should().BeTrue();
        _ = envio.PayloadJson.Should().Be(/*lang=json,strict*/ "{\"a\":2}");
        _ = envio.ExternalId.Should().Be(externalId);
    }

    [Fact]
    public void ReintentarManualmente_FailedKnownDocument_ResendsTheStoredPayload()
    {
        var envio = En(EstadoEnvioSunat.Fallido);

        var result = envio.ReintentarManualmente();

        _ = result.Value.Should().BeFalse();
        _ = envio.Estado.Should().Be(EstadoEnvioSunat.Pendiente);
        _ = envio.RequiereEmision.Should().BeTrue();
        _ = envio.ActualizarPayload("ruta", "{}").Error.Code.Should().Be("SunatEnvio.Payload.NoEditable");
    }

    [Fact]
    public void ReintentarManualmente_FailedVoid_GoesBackToTheVoidWithoutTheMarker()
    {
        var envio = En(EstadoEnvioSunat.BajaEnCurso);
        _ = envio.Reintentar("Sunat.Baja.Solicitada");
        _ = envio.Registrar(EstadoEnvioSunat.Fallido, null, "Sunat.Baja.Rechazada");

        var result = envio.ReintentarManualmente();

        _ = result.Value.Should().BeFalse();
        _ = envio.Estado.Should().Be(EstadoEnvioSunat.BajaEnCurso);
        _ = envio.UltimoCodigo.Should().BeNull();
    }

    [Theory]
    [InlineData(EstadoEnvioSunat.Rechazado)]
    [InlineData(EstadoEnvioSunat.Aceptado)]
    [InlineData(EstadoEnvioSunat.EnProceso)]
    [InlineData(EstadoEnvioSunat.DadoDeBaja)]
    public void ReintentarManualmente_NotFailedNorPending_Fails(EstadoEnvioSunat estado) =>
        _ = En(estado).ReintentarManualmente().Error.Code.Should().Be("SunatEnvio.Reintento.NoPermitido");

    [Fact]
    public void RegistrarDetalleSunat_MissingValues_KeepTheStoredOnes()
    {
        var envio = Nuevo();
        envio.RegistrarDetalleSunat("B001-7", "digest", "0", new string('m', 600), "[]");

        envio.RegistrarDetalleSunat(null, null, null, null, null);

        _ = envio.FullNumber.Should().Be("B001-7");
        _ = envio.DigestValue.Should().Be("digest");
        _ = envio.SunatCode.Should().Be("0");
        _ = envio.SunatMessage.Should().HaveLength(SunatEnvio.SunatMessageMaxLength);
        _ = envio.WarningsJson.Should().Be("[]");
    }
}
