using FluentAssertions;
using Moq;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Sunat.Commands.ReintentarEnvioSunat;
using SOFIA.Application.Sunat.Contracts;
using SOFIA.Application.Sunat.Envios;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;

namespace SOFIA.UnitTests.Sunat;

public class ReintentarEnvioSunatCommandHandlerTests
{
    private readonly SunatEscenario _e = new();
    private readonly Mock<ICurrentUser> _currentUser = new();

    public ReintentarEnvioSunatCommandHandlerTests()
    {
        _ = _e.Configuracion();
        _ = _currentUser.Setup(u => u.IsAuthenticated).Returns(true);
        _ = _currentUser.Setup(u => u.SucursalId).Returns(_e.Sucursal.Id.ToString());
    }

    private Task<Result> Reintentar(Guid comprobanteId)
    {
        var context = _e.Build();
        return new ReintentarEnvioSunatCommandHandler(context, _currentUser.Object, new SunatPayloadBuilder(context))
            .Handle(new ReintentarEnvioSunatCommand(comprobanteId), CancellationToken.None);
    }

    private (SunatComprobanteEmitido Comprobante, SunatEnvio Envio) Fallido(bool conDocumento = false, decimal totalComprobante = 10m)
    {
        var venta = _e.Venta([_e.Linea(1, 10m)]);
        var comprobante = _e.Comprobante(venta, _e.SerieBoleta, totalComprobante);
        var envio = SunatEnvio.Create(_e.EmpresaId, comprobante.Id, venta.Id.ToString(), SunatEnvioProcessor.RutaNoConstruida, SunatEnvioProcessor.PayloadNoConstruido, "03", "B001", 7).Value!;
        _ = envio.Registrar(EstadoEnvioSunat.Fallido, conDocumento ? Guid.NewGuid() : null, "Sunat.Total.NoCuadra");
        _e.Envios.Add(envio);
        return (comprobante, envio);
    }

    [Fact]
    public async Task Handle_FailedBeforeTheApiKnewIt_RequeuesAndRebuildsThePayloadWithTheSameExternalId()
    {
        var (comprobante, envio) = Fallido();
        var externalId = envio.ExternalId;

        var result = await Reintentar(comprobante.Id);

        _ = result.IsSuccess.Should().BeTrue();
        _ = envio.Estado.Should().Be(EstadoEnvioSunat.Pendiente);
        _ = envio.ExternalId.Should().Be(externalId);
        _ = envio.Ruta.Should().Be(SunatRutas.Invoices);
        _ = envio.PayloadJson.Should().Contain(externalId);
        _ = envio.UltimoCodigo.Should().BeNull();
        _e.Context.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_FailedAfterTheApiKnewIt_RequeuesWithoutTouchingThePayload()
    {
        var (comprobante, envio) = Fallido(conDocumento: true);

        var result = await Reintentar(comprobante.Id);

        _ = result.IsSuccess.Should().BeTrue();
        _ = envio.Estado.Should().Be(EstadoEnvioSunat.Pendiente);
        _ = envio.PayloadJson.Should().Be(SunatEnvioProcessor.PayloadNoConstruido);
    }

    [Fact]
    public async Task Handle_RebuildStillFailing_ReturnsTheMappingErrorWithoutSaving()
    {
        var (comprobante, envio) = Fallido(totalComprobante: 11m);

        var result = await Reintentar(comprobante.Id);

        _ = result.Error.Code.Should().Be("Sunat.Total.NoCuadra");
        _ = result.StatusCode.Should().Be(422);
        _e.Context.Verify(c => c.DescartarCambios(), Times.Once);
        _e.Context.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_FailedVoid_GoesBackToBajaEnCursoClearingTheCode()
    {
        var venta = _e.Venta([_e.Linea(1, 10m)]);
        var comprobante = _e.Comprobante(venta, _e.SerieBoleta, 10m);
        var envio = SunatEnvio.Create(_e.EmpresaId, comprobante.Id, venta.Id.ToString(), SunatRutas.Invoices, "{}", "03", "B001", 7).Value!;
        _ = envio.Registrar(EstadoEnvioSunat.Aceptado, Guid.NewGuid(), "0");
        _ = envio.SolicitarBaja();
        _ = envio.Registrar(EstadoEnvioSunat.Fallido, null, SunatEnvioProcessor.BajaRechazada);
        _e.Envios.Add(envio);

        var result = await Reintentar(comprobante.Id);

        _ = result.IsSuccess.Should().BeTrue();
        _ = envio.Estado.Should().Be(EstadoEnvioSunat.BajaEnCurso);
        _ = envio.UltimoCodigo.Should().BeNull();
    }

    [Fact]
    public async Task Handle_PendingDelivery_OnlyWakesUp()
    {
        var venta = _e.Venta([_e.Linea(1, 10m)]);
        var comprobante = _e.Comprobante(venta, _e.SerieBoleta, 10m);
        var envio = SunatEnvio.Create(_e.EmpresaId, comprobante.Id, venta.Id.ToString(), SunatRutas.Invoices, /*lang=json,strict*/ "{\"a\":1}", "03", "B001", 7).Value!;
        _ = envio.Reintentar("Server.Unavailable", TimeSpan.FromHours(1));
        _e.Envios.Add(envio);

        var result = await Reintentar(comprobante.Id);

        _ = result.IsSuccess.Should().BeTrue();
        _ = envio.Estado.Should().Be(EstadoEnvioSunat.Pendiente);
        _ = envio.ProximoIntentoUtc.Should().BeOnOrBefore(DateTime.UtcNow);
        _ = envio.PayloadJson.Should().Be(/*lang=json,strict*/ "{\"a\":1}");
    }

    [Theory]
    [InlineData(EstadoEnvioSunat.Rechazado)]
    [InlineData(EstadoEnvioSunat.Aceptado)]
    [InlineData(EstadoEnvioSunat.EnProceso)]
    public async Task Handle_DeliveryThatIsNotRetryable_IsAConflict(EstadoEnvioSunat estado)
    {
        var venta = _e.Venta([_e.Linea(1, 10m)]);
        var comprobante = _e.Comprobante(venta, _e.SerieBoleta, 10m);
        var envio = SunatEnvio.Create(_e.EmpresaId, comprobante.Id, venta.Id.ToString(), SunatRutas.Invoices, "{}", "03", "B001", 7).Value!;
        _ = envio.Registrar(estado, Guid.NewGuid(), null);
        _e.Envios.Add(envio);

        var result = await Reintentar(comprobante.Id);

        _ = result.Error.Code.Should().Be("SunatEnvio.Reintento.NoPermitido");
        _ = result.StatusCode.Should().Be(409);
        _ = envio.Estado.Should().Be(estado);
    }

    [Fact]
    public async Task Handle_ComprobanteWithoutDelivery_IsNotFound()
    {
        var venta = _e.Venta([_e.Linea(1, 10m)]);
        var comprobante = _e.Comprobante(venta, _e.SerieBoleta, 10m);

        var result = await Reintentar(comprobante.Id);

        _ = result.Error.Code.Should().Be("SunatEnvio.NotFound");
        _ = result.StatusCode.Should().Be(404);
    }

    [Fact]
    public async Task Handle_ComprobanteOfAnotherBranch_IsForbidden()
    {
        var (comprobante, envio) = Fallido();
        _ = _currentUser.Setup(u => u.SucursalId).Returns(Guid.NewGuid().ToString());

        var result = await Reintentar(comprobante.Id);

        _ = result.Error.Code.Should().Be("SunatComprobante.Forbidden");
        _ = result.StatusCode.Should().Be(403);
        _ = envio.Estado.Should().Be(EstadoEnvioSunat.Fallido);
    }

    [Fact]
    public async Task Handle_UnknownComprobante_IsNotFound()
    {
        var result = await Reintentar(Guid.NewGuid());

        _ = result.StatusCode.Should().Be(404);
        _ = result.Error.Code.Should().Be("SunatComprobante.NotFound");
    }

    [Fact]
    public async Task Handle_BillingDisabled_IsAConflict()
    {
        var (comprobante, envio) = Fallido();
        _e.Configuraciones.Clear();

        var result = await Reintentar(comprobante.Id);

        _ = result.Error.Code.Should().Be("SunatFacturacion.NoConfigurada");
        _ = envio.Estado.Should().Be(EstadoEnvioSunat.Fallido);
    }
}
