using System.Text;
using FluentAssertions;
using FluentValidation.TestHelper;
using Microsoft.EntityFrameworkCore;
using Moq;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Sunat;
using SOFIA.Application.Sunat.Commands.RecibirWebhookSunat;
using SOFIA.Application.Sunat.Contracts;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;

namespace SOFIA.UnitTests.Sunat;

public class RecibirWebhookSunatCommandHandlerTests
{
    private readonly SunatEscenario _e = new();
    private readonly Mock<ISecretosSunat> _secretos = new();
    private readonly string _secreto = SunatTestData.Secreto();
    private readonly SunatTenantConfig _config;

    public RecibirWebhookSunatCommandHandlerTests()
    {
        _config = SunatTenantConfig.Create(_e.EmpresaId, "v1.api", "v1.webhook", true, DateTime.UtcNow.AddDays(-1)).Value!;
        _e.Configuraciones.Add(_config);
        _ = _secretos.Setup(s => s.Descifrar("v1.webhook", _e.EmpresaId, PropositoSecretoSunat.WebhookSecret)).Returns(Result.Success(_secreto));
    }

    private Task<Result> Recibir(byte[] cuerpo, string? firma = null, Guid? empresaId = null) =>
        new RecibirWebhookSunatCommandHandler(_e.Build(), _secretos.Object)
            .Handle(new RecibirWebhookSunatCommand(empresaId ?? _e.EmpresaId, firma ?? SunatWebhookFirmaTests.Firmar(_secreto, cuerpo, DateTimeOffset.UtcNow), cuerpo), CancellationToken.None);

    private static byte[] Evento(string externalId, Guid? documentId = null) =>
        Encoding.UTF8.GetBytes($$$"""{"eventId":"{{{Guid.NewGuid()}}}","eventType":"document.accepted","data":{"externalId":"{{{externalId}}}","documentId":"{{{documentId ?? Guid.NewGuid()}}}","status":"Accepted"}}""");

    private SunatEnvio Envio(EstadoEnvioSunat estado, string? externalId = null)
    {
        var venta = _e.Venta([_e.Linea(1, 10m)]);
        var comprobante = _e.Comprobante(venta, _e.SerieBoleta, 10m);
        var envio = SunatEnvio.Create(_e.EmpresaId, comprobante.Id, externalId ?? venta.Id.ToString(), SunatRutas.Invoices, "{}", "03", "B001", 7).Value!;
        if (estado != EstadoEnvioSunat.Pendiente)
        {
            _ = envio.Registrar(estado, Guid.NewGuid(), null);
        }

        _e.Envios.Add(envio);
        return envio;
    }

    [Fact]
    public async Task Handle_SignedEventOfAQueuedDelivery_WakesItUp()
    {
        var envio = Envio(EstadoEnvioSunat.EnProceso);
        var antes = envio.ProximoIntentoUtc;

        var result = await Recibir(Evento(envio.ExternalId));

        _ = result.IsSuccess.Should().BeTrue();
        _ = envio.ProximoIntentoUtc.Should().BeBefore(antes);
        _ = envio.Estado.Should().Be(EstadoEnvioSunat.EnProceso);
        _e.Context.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_VoidBatchEvent_WakesTheSalesDelivery()
    {
        var envio = Envio(EstadoEnvioSunat.Aceptado);
        _ = envio.SolicitarBaja();
        _ = envio.Reintentar(null, TimeSpan.FromHours(1));

        var result = await Recibir(Evento($"baja-{envio.ExternalId}"));

        _ = result.IsSuccess.Should().BeTrue();
        _ = envio.ProximoIntentoUtc.Should().BeOnOrBefore(DateTime.UtcNow);
    }

    [Fact]
    public async Task Handle_EventOfAClosedDelivery_LeavesItUntouched()
    {
        var envio = Envio(EstadoEnvioSunat.Rechazado);
        var antes = envio.ProximoIntentoUtc;

        var result = await Recibir(Evento(envio.ExternalId));

        _ = result.IsSuccess.Should().BeTrue();
        _ = envio.ProximoIntentoUtc.Should().Be(antes);
        _e.Context.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_DuplicatedEvent_IsHarmless()
    {
        var envio = Envio(EstadoEnvioSunat.EnProceso);
        var cuerpo = Evento(envio.ExternalId);

        _ = await Recibir(cuerpo);
        var segundo = await Recibir(cuerpo);

        _ = segundo.IsSuccess.Should().BeTrue();
        _ = envio.Estado.Should().Be(EstadoEnvioSunat.EnProceso);
    }

    [Fact]
    public async Task Handle_UnknownExternalId_AnswersOk()
    {
        var result = await Recibir(Evento(Guid.NewGuid().ToString()));

        _ = result.IsSuccess.Should().BeTrue();
        _e.Context.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_DeliveryOfAnotherCompany_IsNotWoken()
    {
        var envio = Envio(EstadoEnvioSunat.EnProceso);
        _ = envio.ConTenant(Guid.NewGuid());
        var antes = envio.ProximoIntentoUtc;

        _ = await Recibir(Evento(envio.ExternalId));

        _ = envio.ProximoIntentoUtc.Should().Be(antes);
    }

    [Fact]
    public async Task Handle_WrongSignature_IsUnauthorized()
    {
        var envio = Envio(EstadoEnvioSunat.EnProceso);
        var cuerpo = Evento(envio.ExternalId);

        var result = await Recibir(cuerpo, SunatWebhookFirmaTests.Firmar(SunatTestData.Secreto(), cuerpo, DateTimeOffset.UtcNow));

        _ = result.Error.Code.Should().Be("SunatWebhook.Firma.Invalida");
        _ = result.StatusCode.Should().Be(401);
    }

    [Fact]
    public async Task Handle_CompanyWithoutWebhookSecret_IsUnauthorized()
    {
        _e.Configuraciones.Clear();
        _e.Configuraciones.Add(SunatTenantConfig.Create(_e.EmpresaId, "v1.api", null, true, DateTime.UtcNow).Value!);

        var result = await Recibir(Evento("x"));

        _ = result.StatusCode.Should().Be(401);
    }

    [Fact]
    public async Task Handle_DisabledCompany_IsUnauthorized()
    {
        _ = _config.Update("v1.api", null, false, _config.DesdeUtc);

        var result = await Recibir(Evento("x"));

        _ = result.StatusCode.Should().Be(401);
    }

    [Fact]
    public async Task Handle_SecretThatCannotBeDecrypted_IsUnauthorized()
    {
        _ = _secretos.Setup(s => s.Descifrar(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<PropositoSecretoSunat>()))
            .Returns(Result.Failure<string>(Error.Failure("SecretosSunat.Invalido", "bad")));

        var result = await Recibir(Evento("x"));

        _ = result.StatusCode.Should().Be(401);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[1,2]")]
    [InlineData(/*lang=json,strict*/ """{"data":"x"}""")]
    [InlineData(/*lang=json,strict*/ """{"eventId":"1"}""")]
    public async Task Handle_SignedButMalformedBody_IsABadRequestNotA500(string texto)
    {
        var result = await Recibir(Encoding.UTF8.GetBytes(texto));

        _ = result.Error.Code.Should().Be("SunatWebhook.Cuerpo.Invalido");
        _ = result.StatusCode.Should().Be(400);
    }

    [Fact]
    public async Task Handle_ConcurrencyConflictOnSave_IsStillOk()
    {
        var envio = Envio(EstadoEnvioSunat.EnProceso);
        var context = _e.Build();
        _ = _e.Context.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new DbUpdateConcurrencyException("changed"));
        var cuerpo = Evento(envio.ExternalId);

        var result = await new RecibirWebhookSunatCommandHandler(context, _secretos.Object)
            .Handle(new RecibirWebhookSunatCommand(_e.EmpresaId, SunatWebhookFirmaTests.Firmar(_secreto, cuerpo, DateTimeOffset.UtcNow), cuerpo), CancellationToken.None);

        _ = result.IsSuccess.Should().BeTrue();
        _e.Context.Verify(c => c.DescartarCambios(), Times.Once);
    }

    [Fact]
    public void Validate_BodyOver64Kb_Fails() =>
        new RecibirWebhookSunatCommandValidator().TestValidate(new RecibirWebhookSunatCommand(Guid.NewGuid(), "t=1,v1=a", new byte[(64 * 1024) + 1]))
            .ShouldHaveValidationErrorFor(x => x.Cuerpo);

    [Fact]
    public void Validate_EmptyBody_Fails() =>
        new RecibirWebhookSunatCommandValidator().TestValidate(new RecibirWebhookSunatCommand(Guid.NewGuid(), "t=1,v1=a", []))
            .ShouldHaveValidationErrorFor(x => x.Cuerpo);
}
