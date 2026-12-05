using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Sunat.Contracts;
using SOFIA.Application.Sunat.Envios;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;

namespace SOFIA.UnitTests.Sunat;

public class SunatEnvioProcessorTests
{
    private readonly SunatEscenario _e = new();
    private readonly Mock<ISunatBillingClient> _client = new();
    private readonly string _apiKey = SunatTestData.ApiKey();
    private readonly SunatTenantConfig _config;

    public SunatEnvioProcessorTests()
    {
        _config = _e.Configuracion();
        _ = _client.Setup(c => c.Habilitado).Returns(true);
    }

    private async Task<bool> Procesar()
    {
        var context = _e.Build();
        var processor = new SunatEnvioProcessor(context, new SunatPayloadBuilder(context), _client.Object, NullLogger<SunatEnvioProcessor>.Instance);
        return await processor.ProcesarAsync(_config, _apiKey, CancellationToken.None);
    }

    private SunatComprobanteEmitido BoletaPendiente(decimal precio = 50m)
    {
        var venta = _e.Venta([_e.Linea(1, precio)]);
        return _e.Comprobante(venta, _e.SerieBoleta, precio);
    }

    private static SunatDocumentResponse Documento(string status, IReadOnlyList<string>? notas = null, decimal total = 50m, Guid? id = null) => new()
    {
        Id = id ?? Guid.NewGuid(),
        Status = status,
        FullNumber = "B001-7",
        DigestValue = "digest",
        Sunat = new SunatResult("0", "La Boleta ha sido aceptada", notas),
        Totals = new SunatTotals(Math.Round(total / 1.18m, 2), 0, 0, 0, total - Math.Round(total / 1.18m, 2), total),
        Links = new SunatLinks("/self", "/xml", "/cdr", "/pdf")
    };

    private void Emitir(SunatApiResponse<SunatDocumentResponse> respuesta) =>
        _client.Setup(c => c.EmitirAsync(It.IsAny<string>(), It.IsAny<string>(), _apiKey, It.IsAny<CancellationToken>())).ReturnsAsync(respuesta);

    private SunatEnvio EnvioExistente(SunatComprobanteEmitido comprobante, EstadoEnvioSunat estado, Guid documentoId, string externalId)
    {
        var envio = SunatEnvio.Create(_e.EmpresaId, comprobante.Id, externalId, SunatRutas.Invoices, "{}", "03", "B001", 7).Value!;
        _ = envio.Registrar(estado, documentoId, null);
        _e.Envios.Add(envio);
        return envio;
    }

    [Fact]
    public async Task ProcesarAsync_NewBoletaAccepted_QueuesSendsTheStoredPayloadAndAcceptsIt()
    {
        var comprobante = BoletaPendiente();
        Emitir(SunatApiResponse<SunatDocumentResponse>.Success(201, Documento(SunatDocumentStatus.Accepted)));

        var credenciales = await Procesar();

        _ = credenciales.Should().BeTrue();
        var envio = _e.EnviosAgregados.Should().ContainSingle().Subject;
        _ = envio.Estado.Should().Be(EstadoEnvioSunat.Aceptado);
        _ = envio.DocumentoApiId.Should().NotBeNull();
        _ = envio.FullNumber.Should().Be("B001-7");
        _ = envio.DigestValue.Should().Be("digest");
        _ = comprobante.EstadoAceptacion.Should().Be(EstadoComprobanteSunat.Aceptado);
        _ = comprobante.HashFirmaDigital.Should().Be("digest");
        _client.Verify(c => c.EmitirAsync(SunatRutas.Invoices, envio.PayloadJson, _apiKey, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ProcesarAsync_AcceptedWithSunatNotes_IsObservadoAndStoresTheNotes()
    {
        _ = BoletaPendiente();
        Emitir(SunatApiResponse<SunatDocumentResponse>.Success(201, Documento(SunatDocumentStatus.Accepted, ["4287 - nota de prueba"])));

        _ = await Procesar();

        var envio = _e.EnviosAgregados.Single();
        _ = envio.Estado.Should().Be(EstadoEnvioSunat.Observado);
        _ = envio.WarningsJson.Should().Contain("Sunat.Nota").And.Contain("4287");
    }

    [Fact]
    public async Task ProcesarAsync_TransientFailure_KeepsItPendingWithBackoffAndTheCode()
    {
        _ = BoletaPendiente();
        Emitir(SunatApiResponse<SunatDocumentResponse>.Failure(503, "Server.Unavailable", "down"));

        var credenciales = await Procesar();

        _ = credenciales.Should().BeTrue();
        var envio = _e.EnviosAgregados.Single();
        _ = envio.Estado.Should().Be(EstadoEnvioSunat.Pendiente);
        _ = envio.Intentos.Should().Be(1);
        _ = envio.UltimoCodigo.Should().Be("Server.Unavailable");
        _ = envio.ProximoIntentoUtc.Should().BeAfter(DateTime.UtcNow);
    }

    [Fact]
    public async Task ProcesarAsync_UnknownOutcome_KeepsTheSamePayloadForTheRetry()
    {
        _ = BoletaPendiente();
        Emitir(SunatApiResponse<SunatDocumentResponse>.Unknown("Request.Timeout", "timeout"));

        _ = await Procesar();

        var envio = _e.EnviosAgregados.Single();
        _ = envio.Estado.Should().Be(EstadoEnvioSunat.Pendiente);
        _ = envio.RequiereEmision.Should().BeTrue();
        _ = envio.PayloadJson.Should().Contain(envio.ExternalId);
    }

    [Fact]
    public async Task ProcesarAsync_TaxValidationError_FailsWithoutRetrying()
    {
        _ = BoletaPendiente();
        Emitir(SunatApiResponse<SunatDocumentResponse>.Failure(400, "Document.Customer.Required", "customer"));

        _ = await Procesar();

        var envio = _e.EnviosAgregados.Single();
        _ = envio.Estado.Should().Be(EstadoEnvioSunat.Fallido);
        _ = envio.UltimoCodigo.Should().Be("Document.Customer.Required");
    }

    [Fact]
    public async Task ProcesarAsync_CredentialsRefused_StopsTheCompanyCycleAndReportsIt()
    {
        _ = BoletaPendiente();
        _ = BoletaPendiente(30m);
        Emitir(SunatApiResponse<SunatDocumentResponse>.Failure(401, "Auth.ApiKey.Invalid", "key"));

        var credenciales = await Procesar();

        _ = credenciales.Should().BeFalse();
        _client.Verify(c => c.EmitirAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        _ = _e.EnviosAgregados.Should().HaveCount(2).And.OnlyContain(e => e.Estado == EstadoEnvioSunat.Pendiente);
    }

    [Fact]
    public async Task ProcesarAsync_UnmappableComprobante_IsRecordedAsFailedOnceWithoutCallingTheApi()
    {
        var venta = _e.Venta([_e.Linea(1, 10m)]);
        var comprobante = _e.Comprobante(venta, _e.SerieBoleta, 11m);

        _ = await Procesar();
        _ = await Procesar();

        var envio = _e.EnviosAgregados.Should().ContainSingle().Subject;
        _ = envio.ComprobanteId.Should().Be(comprobante.Id);
        _ = envio.Estado.Should().Be(EstadoEnvioSunat.Fallido);
        _ = envio.UltimoCodigo.Should().Be("Sunat.Total.NoCuadra");
        _ = envio.ExternalId.Should().Be(venta.Id.ToString());
        _ = envio.Ruta.Should().Be(SunatEnvioProcessor.RutaNoConstruida);
        _client.Verify(c => c.EmitirAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ProcesarAsync_UnmappableComprobante_DoesNotStarveTheOthers()
    {
        var mala = _e.Venta([_e.Linea(1, 10m)]);
        _ = _e.Comprobante(mala, _e.SerieBoleta, 11m, fecha: DateTime.UtcNow.AddMinutes(-5));
        _ = BoletaPendiente();
        Emitir(SunatApiResponse<SunatDocumentResponse>.Success(201, Documento(SunatDocumentStatus.Accepted)));

        _ = await Procesar();

        _ = _e.EnviosAgregados.Should().HaveCount(2);
        _ = _e.EnviosAgregados.Should().ContainSingle(e => e.Estado == EstadoEnvioSunat.Aceptado);
    }

    [Fact]
    public async Task ProcesarAsync_ComprobanteIssuedBeforeBillingStarted_IsNeverQueued()
    {
        var venta = _e.Venta([_e.Linea(1, 50m)]);
        _ = _e.Comprobante(venta, _e.SerieBoleta, 50m, fecha: _config.DesdeUtc.AddMinutes(-1));

        _ = await Procesar();

        _ = _e.EnviosAgregados.Should().BeEmpty();
    }

    [Fact]
    public async Task ProcesarAsync_ComprobanteOfAnotherCompany_IsNeverQueued()
    {
        _ = BoletaPendiente().ConTenant(Guid.NewGuid());

        _ = await Procesar();

        _ = _e.EnviosAgregados.Should().BeEmpty();
    }

    [Fact]
    public async Task ProcesarAsync_DocumentAlreadyKnownByTheApi_IsQueriedNotReissued()
    {
        var comprobante = BoletaPendiente();
        var documentoId = Guid.NewGuid();
        var envio = EnvioExistente(comprobante, EstadoEnvioSunat.EnProceso, documentoId, comprobante.TransaccionId.ToString());
        envio.Despertar();
        _ = _client.Setup(c => c.ConsultarAsync(documentoId, _apiKey, It.IsAny<CancellationToken>()))
            .ReturnsAsync(SunatApiResponse<SunatDocumentResponse>.Success(200, Documento(SunatDocumentStatus.Accepted, id: documentoId)));

        _ = await Procesar();

        _ = envio.Estado.Should().Be(EstadoEnvioSunat.Aceptado);
        _client.Verify(c => c.EmitirAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ProcesarAsync_StillSending_StaysInProgress()
    {
        _ = BoletaPendiente();
        Emitir(SunatApiResponse<SunatDocumentResponse>.Success(202, Documento(SunatDocumentStatus.Sending)));

        _ = await Procesar();

        var envio = _e.EnviosAgregados.Single();
        _ = envio.Estado.Should().Be(EstadoEnvioSunat.EnProceso);
        _ = envio.RequiereEmision.Should().BeFalse();
    }

    [Fact]
    public async Task ProcesarAsync_RejectedBySunat_IsClosedAsRechazado()
    {
        var comprobante = BoletaPendiente();
        Emitir(SunatApiResponse<SunatDocumentResponse>.Success(201, Documento(SunatDocumentStatus.Rejected)));

        _ = await Procesar();

        _ = _e.EnviosAgregados.Single().Estado.Should().Be(EstadoEnvioSunat.Rechazado);
        _ = comprobante.EstadoAceptacion.Should().Be(EstadoComprobanteSunat.Rechazado);
    }

    [Fact]
    public async Task ProcesarAsync_ConcurrencyConflictOnSave_IsSwallowedAndTheTrackerCleared()
    {
        _ = BoletaPendiente();
        Emitir(SunatApiResponse<SunatDocumentResponse>.Success(201, Documento(SunatDocumentStatus.Accepted)));
        var context = _e.Build();
        _ = _e.Context.SetupSequence(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1)
            .ThrowsAsync(new DbUpdateConcurrencyException("changed"));
        var processor = new SunatEnvioProcessor(context, new SunatPayloadBuilder(context), _client.Object, NullLogger<SunatEnvioProcessor>.Instance);

        var credenciales = await processor.ProcesarAsync(_config, _apiKey, CancellationToken.None);

        _ = credenciales.Should().BeTrue();
        _e.Context.Verify(c => c.DescartarCambios(), Times.AtLeast(2));
    }

    [Fact]
    public async Task ProcesarAsync_OneDocumentThrowing_DoesNotStopTheNext()
    {
        _ = BoletaPendiente();
        _ = BoletaPendiente(30m);
        _ = _client.SetupSequence(c => c.EmitirAsync(It.IsAny<string>(), It.IsAny<string>(), _apiKey, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("boom"))
            .ReturnsAsync(SunatApiResponse<SunatDocumentResponse>.Success(201, Documento(SunatDocumentStatus.Accepted, total: 30m)));

        _ = await Procesar();

        _client.Verify(c => c.EmitirAsync(It.IsAny<string>(), It.IsAny<string>(), _apiKey, It.IsAny<CancellationToken>()), Times.Exactly(2));
        _ = _e.EnviosAgregados.Should().ContainSingle(e => e.Estado == EstadoEnvioSunat.Aceptado);
    }

    private (SunatEnvio Envio, Guid DocumentoId, Venta Venta) VentaAceptadaYAnulada()
    {
        var venta = _e.Venta([_e.Linea(1, 50m)]);
        var comprobante = _e.Comprobante(venta, _e.SerieBoleta, 50m);
        var documentoId = Guid.NewGuid();
        var envio = EnvioExistente(comprobante, EstadoEnvioSunat.Aceptado, documentoId, venta.Id.ToString());
        _ = comprobante.Anular();
        _ = venta.Anular("Error de digitacion");
        return (envio, documentoId, venta);
    }

    [Fact]
    public async Task ProcesarAsync_AcceptedDocumentVoidedLocally_RequestsTheVoidWithTheSaleId()
    {
        var (envio, documentoId, venta) = VentaAceptadaYAnulada();
        _ = _client.Setup(c => c.ConsultarAsync(documentoId, _apiKey, It.IsAny<CancellationToken>()))
            .ReturnsAsync(SunatApiResponse<SunatDocumentResponse>.Success(200, Documento(SunatDocumentStatus.Accepted, id: documentoId)));
        _ = _client.Setup(c => c.AnularAsync(It.IsAny<SunatVoidRequest>(), _apiKey, It.IsAny<CancellationToken>()))
            .ReturnsAsync(SunatApiResponse<SunatVoidResponse>.Success(202, new SunatVoidResponse { Batches = [new SunatVoidBatch { Status = "Pending" }] }));

        _ = await Procesar();

        _client.Verify(c => c.AnularAsync(
            It.Is<SunatVoidRequest>(r => r.ExternalId == $"baja-{venta.Id}" && r.Documents.Single().DocumentId == documentoId && r.Documents.Single().Reason == "Error de digitacion"),
            _apiKey, It.IsAny<CancellationToken>()), Times.Once);
        _ = envio.Estado.Should().Be(EstadoEnvioSunat.BajaEnCurso);
        _ = envio.EsBaja.Should().BeTrue();
        _ = envio.UltimoCodigo.Should().Be(SunatEnvioProcessor.BajaSolicitada);
    }

    [Fact]
    public async Task ProcesarAsync_VoidConfirmedBySunat_EndsDadoDeBaja()
    {
        var (envio, documentoId, _) = VentaAceptadaYAnulada();
        _ = envio.SolicitarBaja();
        _ = _client.Setup(c => c.ConsultarAsync(documentoId, _apiKey, It.IsAny<CancellationToken>()))
            .ReturnsAsync(SunatApiResponse<SunatDocumentResponse>.Success(200, Documento(SunatDocumentStatus.Voided, id: documentoId)));

        _ = await Procesar();

        _ = envio.Estado.Should().Be(EstadoEnvioSunat.DadoDeBaja);
        _client.Verify(c => c.AnularAsync(It.IsAny<SunatVoidRequest>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ProcesarAsync_StillAcceptedAfterTheVoidWasRequested_FailsInsteadOfLooping()
    {
        var (envio, documentoId, _) = VentaAceptadaYAnulada();
        _ = envio.SolicitarBaja();
        _ = envio.Reintentar(SunatEnvioProcessor.BajaSolicitada, TimeSpan.Zero);
        _ = _client.Setup(c => c.ConsultarAsync(documentoId, _apiKey, It.IsAny<CancellationToken>()))
            .ReturnsAsync(SunatApiResponse<SunatDocumentResponse>.Success(200, Documento(SunatDocumentStatus.Accepted, id: documentoId)));

        _ = await Procesar();

        _ = envio.Estado.Should().Be(EstadoEnvioSunat.Fallido);
        _ = envio.UltimoCodigo.Should().Be(SunatEnvioProcessor.BajaRechazada);
        _client.Verify(c => c.AnularAsync(It.IsAny<SunatVoidRequest>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ProcesarAsync_VoidPastTheDeadline_FailsWithTheApiCode()
    {
        var (envio, documentoId, _) = VentaAceptadaYAnulada();
        _ = _client.Setup(c => c.ConsultarAsync(documentoId, _apiKey, It.IsAny<CancellationToken>()))
            .ReturnsAsync(SunatApiResponse<SunatDocumentResponse>.Success(200, Documento(SunatDocumentStatus.Accepted, id: documentoId)));
        _ = _client.Setup(c => c.AnularAsync(It.IsAny<SunatVoidRequest>(), _apiKey, It.IsAny<CancellationToken>()))
            .ReturnsAsync(SunatApiResponse<SunatVoidResponse>.Failure(422, "Void.Document.DeadlineExceeded", "late"));

        _ = await Procesar();

        _ = envio.Estado.Should().Be(EstadoEnvioSunat.Fallido);
        _ = envio.UltimoCodigo.Should().Be("Void.Document.DeadlineExceeded");
    }

    [Fact]
    public void Advertencias_NoWarningsNorNotes_IsNullSoTheStoredValueIsKept() =>
        SunatEnvioProcessor.Advertencias(new SunatDocumentResponse()).Should().BeNull();

    [Fact]
    public void Advertencias_ApiWarningAndSunatNote_AreStoredTogether()
    {
        var json = SunatEnvioProcessor.Advertencias(new SunatDocumentResponse
        {
            Warnings = [new SunatMessage("Document.Branch.EstablishmentCode.Missing", "warn")],
            Sunat = new SunatResult("0", "ok", ["nota"])
        });

        _ = json.Should().Contain("Document.Branch.EstablishmentCode.Missing").And.Contain("Sunat.Nota");
    }

    private (SunatEnvio Nota, SunatComprobanteEmitido Origen) NotaEnCola(DateTime? fechaOrigen = null)
    {
        var linea = _e.Linea(1, 50m);
        var venta = _e.Venta([linea]);
        var origen = _e.Comprobante(venta, _e.SerieBoleta, 50m, fecha: fechaOrigen, numero: 3);
        var nota = _e.Comprobante(venta, _e.SerieNotaB, 50m, numero: 9);
        var detalles = new List<DevolucionDetalle> { DevolucionDetalle.Create(linea.Id, 1m, DestinoDevolucion.Cuarentena_DIGEMID).Value! };
        var devolucion = DevolucionCabecera.Create(origen.Id, nota.Id, Guid.NewGuid(), "07", "Producto vencido", DateTime.UtcNow, detalles).Value!.ConTenant(_e.EmpresaId);
        _e.Devoluciones.Add(devolucion);
        _e.DetallesDevolucion.AddRange(devolucion.Detalles);
        var envio = SunatEnvio.Create(_e.EmpresaId, nota.Id, devolucion.Id.ToString(), SunatRutas.CreditNotes, "{}", "07", "BC01", 9).Value!;
        _e.Envios.Add(envio);
        return (envio, origen);
    }

    private SunatEnvio EnvioOrigen(SunatComprobanteEmitido origen, EstadoEnvioSunat estado, Guid? documentoId)
    {
        var envio = SunatEnvio.Create(_e.EmpresaId, origen.Id, origen.TransaccionId.ToString(), SunatRutas.Invoices, "{}", "03", "B001", 3).Value!;
        _ = envio.Registrar(estado, documentoId, null);
        _e.Envios.Add(envio);
        return envio;
    }

    private void NotaEspera(string codigo, int status = 409) =>
        _client.Setup(c => c.EmitirAsync(SunatRutas.CreditNotes, It.IsAny<string>(), _apiKey, It.IsAny<CancellationToken>()))
            .ReturnsAsync(SunatApiResponse<SunatDocumentResponse>.Failure(status, codigo, "affected"));

    [Theory]
    [InlineData(EstadoEnvioSunat.Rechazado, "Document.Affected.NotAccepted", 409)]
    [InlineData(EstadoEnvioSunat.DadoDeBaja, "Document.Affected.NotAccepted", 409)]
    [InlineData(EstadoEnvioSunat.Rechazado, "Document.Affected.NotFound", 422)]
    public async Task ProcesarAsync_CreditNoteOfARejectedOrVoidedDocument_FailsInsteadOfRetryingForever(EstadoEnvioSunat estadoOrigen, string codigo, int status)
    {
        var (nota, origen) = NotaEnCola();
        _ = EnvioOrigen(origen, estadoOrigen, Guid.NewGuid());
        NotaEspera(codigo, status);

        _ = await Procesar();

        _ = nota.Estado.Should().Be(EstadoEnvioSunat.Fallido);
        _ = nota.UltimoCodigo.Should().Be(codigo);
    }

    [Fact]
    public async Task ProcesarAsync_CreditNoteOfADocumentThatFailedBeforeReachingTheApi_Fails()
    {
        var (nota, origen) = NotaEnCola();
        _ = EnvioOrigen(origen, EstadoEnvioSunat.Fallido, null);
        NotaEspera("Document.Affected.NotFound", 422);

        _ = await Procesar();

        _ = nota.Estado.Should().Be(EstadoEnvioSunat.Fallido);
    }

    [Fact]
    public async Task ProcesarAsync_CreditNoteOfADocumentFailedInTheApi_KeepsRetrying()
    {
        var (nota, origen) = NotaEnCola();
        _ = EnvioOrigen(origen, EstadoEnvioSunat.Fallido, Guid.NewGuid());
        NotaEspera("Document.Affected.NotAccepted");

        _ = await Procesar();

        _ = nota.Estado.Should().Be(EstadoEnvioSunat.Pendiente);
        _ = nota.Intentos.Should().Be(1);
    }

    [Fact]
    public async Task ProcesarAsync_CreditNoteOfADocumentStillInProcess_KeepsRetryingWithBackoff()
    {
        var (nota, origen) = NotaEnCola();
        _ = EnvioOrigen(origen, EstadoEnvioSunat.EnProceso, Guid.NewGuid());
        NotaEspera("Document.Affected.NotAccepted");

        _ = await Procesar();

        _ = nota.Estado.Should().Be(EstadoEnvioSunat.Pendiente);
        _ = nota.UltimoCodigo.Should().Be("Document.Affected.NotAccepted");
        _ = nota.ProximoIntentoUtc.Should().BeAfter(DateTime.UtcNow);
    }

    [Fact]
    public async Task ProcesarAsync_CreditNoteOfADocumentStillPending_KeepsRetrying()
    {
        var (nota, origen) = NotaEnCola();
        var envioOrigen = EnvioOrigen(origen, EstadoEnvioSunat.EnProceso, Guid.NewGuid());
        envioOrigen.Asignar(nameof(SunatEnvio.Estado), EstadoEnvioSunat.Pendiente);
        NotaEspera("Document.Affected.NotFound", 422);

        _ = await Procesar();

        _ = nota.Estado.Should().Be(EstadoEnvioSunat.Pendiente);
    }

    [Fact]
    public async Task ProcesarAsync_CreditNoteOfADocumentWithoutDeliveryBeforeBillingStarted_Fails()
    {
        var (nota, _) = NotaEnCola(DateTime.UtcNow.AddDays(-60));
        NotaEspera("Document.Affected.NotFound", 422);

        _ = await Procesar();

        _ = nota.Estado.Should().Be(EstadoEnvioSunat.Fallido);
        _client.Verify(c => c.EmitirAsync(SunatRutas.Invoices, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ProcesarAsync_CreditNoteOfADocumentQueuedInTheSameCycle_KeepsRetrying()
    {
        var (nota, _) = NotaEnCola();
        _ = _client.Setup(c => c.EmitirAsync(SunatRutas.Invoices, It.IsAny<string>(), _apiKey, It.IsAny<CancellationToken>()))
            .ReturnsAsync(SunatApiResponse<SunatDocumentResponse>.Failure(503, "Server.Unavailable", "down"));
        NotaEspera("Document.Affected.NotFound", 422);

        _ = await Procesar();

        _ = _e.EnviosAgregados.Should().ContainSingle(e => e.DocumentType == "03");
        _ = nota.Estado.Should().Be(EstadoEnvioSunat.Pendiente);
    }

    [Fact]
    public async Task ProcesarAsync_FailedCreditNoteRetriedAfterItsDocumentIsAccepted_IsAccepted()
    {
        var (nota, origen) = NotaEnCola();
        var envioOrigen = EnvioOrigen(origen, EstadoEnvioSunat.Fallido, null);
        NotaEspera("Document.Affected.NotFound", 422);
        _ = await Procesar();
        _ = nota.Estado.Should().Be(EstadoEnvioSunat.Fallido);

        _ = envioOrigen.ReintentarManualmente();
        _ = envioOrigen.Registrar(EstadoEnvioSunat.Aceptado, Guid.NewGuid(), "0");
        _ = nota.ReintentarManualmente().IsSuccess.Should().BeTrue();
        _ = _client.Setup(c => c.EmitirAsync(SunatRutas.CreditNotes, It.IsAny<string>(), _apiKey, It.IsAny<CancellationToken>()))
            .ReturnsAsync(SunatApiResponse<SunatDocumentResponse>.Success(201, Documento(SunatDocumentStatus.Accepted)));
        _ = await Procesar();

        _ = nota.Estado.Should().Be(EstadoEnvioSunat.Aceptado);
    }
}
