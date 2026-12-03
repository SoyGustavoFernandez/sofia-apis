using FluentAssertions;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;

namespace SOFIA.UnitTests.Transferencias.Domain;

public class TransferenciaTests
{
    private readonly Guid _origenId = Guid.NewGuid();
    private readonly Guid _destinoId = Guid.NewGuid();
    private readonly Guid _emisorId = Guid.NewGuid();

    private List<DetalleTransferencia> ValidDetalles(int count = 1)
    {
        var detalles = new List<DetalleTransferencia>();
        for (var i = 0; i < count; i++)
        {
            detalles.Add(DetalleTransferencia.Create(Guid.NewGuid(), 10).Value!);
        }

        return detalles;
    }

    private Transferencia Pendiente() =>
        Transferencia.Solicitar(_origenId, _destinoId, _origenId, _emisorId, DateTimeOffset.UtcNow).Value!;

    private Transferencia Aceptada()
    {
        var transferencia = Pendiente();
        _ = transferencia.Aceptar(_destinoId, DateTimeOffset.UtcNow);
        return transferencia;
    }

    private Transferencia EnTransito(List<DetalleTransferencia>? detalles = null)
    {
        var transferencia = Aceptada();
        _ = transferencia.PrepararDespacho(detalles ?? ValidDetalles(), DateTimeOffset.UtcNow);
        return transferencia;
    }

    // ── Solicitar ───────────────────────────────────────────────────────────

    [Fact]
    public void Solicitar_ShouldFail_WhenBranchesOrEmployeeAreInvalid()
    {
        var ahora = DateTimeOffset.UtcNow;

        _ = Transferencia.Solicitar(Guid.Empty, _destinoId, _destinoId, _emisorId, ahora).IsFailure.Should().BeTrue();
        _ = Transferencia.Solicitar(_origenId, Guid.Empty, _origenId, _emisorId, ahora).IsFailure.Should().BeTrue();
        _ = Transferencia.Solicitar(_origenId, _origenId, _origenId, _emisorId, ahora).IsFailure.Should().BeTrue();
        _ = Transferencia.Solicitar(_origenId, _destinoId, _origenId, Guid.Empty, ahora).IsFailure.Should().BeTrue();
    }

    [Fact]
    public void Solicitar_AceptarYDespachar_ExigeContraparteYRespetaElVencimiento()
    {
        var ahora = DateTimeOffset.UtcNow;
        var cabecera = Transferencia.Solicitar(_origenId, _destinoId, _destinoId, _emisorId, ahora).Value!;
        _ = cabecera.FechaDespacho.Should().BeNull();
        _ = cabecera.EstadoAl(ahora.AddHours(48)).Should().Be(EstadoLogistico.Vencida);
        _ = cabecera.Aceptar(_destinoId, ahora).IsFailure.Should().BeTrue();
        _ = cabecera.Aceptar(_origenId, ahora.AddHours(1)).IsSuccess.Should().BeTrue();
        _ = cabecera.PrepararDespacho(ValidDetalles(), ahora.AddHours(25)).IsFailure.Should().BeTrue();
        _ = cabecera.PrepararDespacho(ValidDetalles(), ahora.AddHours(24)).IsSuccess.Should().BeTrue();
        _ = cabecera.Cancelar("Motivo").IsFailure.Should().BeTrue();
    }

    [Fact]
    public void Reproponer_ExigeOtraAceptacionYNoAdmiteTerceros()
    {
        var ahora = DateTimeOffset.UtcNow;
        var cabecera = Transferencia.Solicitar(_origenId, _destinoId, _origenId, _emisorId, ahora).Value!;
        _ = cabecera.Aceptar(_destinoId, ahora).IsSuccess.Should().BeTrue();
        _ = cabecera.Reproponer(Guid.NewGuid(), ahora).IsFailure.Should().BeTrue();
        _ = cabecera.Reproponer(_destinoId, ahora.AddHours(1)).IsSuccess.Should().BeTrue();
        _ = cabecera.Aceptar(_destinoId, ahora.AddHours(2)).IsFailure.Should().BeTrue();
        _ = cabecera.Aceptar(_origenId, ahora.AddHours(2)).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void Retorno_SoloIncluyeLoRealmenteRecibidoConSusLotesOriginales()
    {
        var detalles = ValidDetalles(2);
        var cabecera = EnTransito(detalles);
        _ = cabecera.Recibir(_emisorId, [(detalles[0].LoteId, 8), (detalles[1].LoteId, 0)]);
        _ = cabecera.SolicitarRetorno(_destinoId, _emisorId, DateTimeOffset.UtcNow).IsFailure.Should().BeTrue();
        _ = cabecera.CerrarDiferencia(_destinoId, "Faltante").IsFailure.Should().BeTrue();
        _ = cabecera.CerrarDiferencia(_origenId, "Faltante").IsSuccess.Should().BeTrue();
        var retorno = cabecera.SolicitarRetorno(_destinoId, _emisorId, DateTimeOffset.UtcNow).Value!;
        _ = retorno.TransferenciaOriginalId.Should().Be(cabecera.Id);
        _ = retorno.SucursalOrigenId.Should().Be(_destinoId);
        _ = retorno.Detalles.Should().ContainSingle().Which.CantidadEnviada.Should().Be(8);
        _ = retorno.Detalles.Single().LoteId.Should().Be(detalles[0].LoteId);
        _ = retorno.DespacharRetorno(DateTimeOffset.UtcNow).IsFailure.Should().BeTrue();
    }

    [Fact]
    public void RecepcionPosterior_SumaUnicamenteLaNuevaEntrega()
    {
        var detalles = ValidDetalles(2);
        var cabecera = EnTransito(detalles);
        _ = cabecera.Recibir(_emisorId, [(detalles[0].LoteId, 10)]).IsFailure.Should().BeTrue();
        _ = cabecera.Recibir(_emisorId, [(detalles[0].LoteId, 8), (detalles[1].LoteId, 10)]).IsSuccess.Should().BeTrue();
        _ = cabecera.Recibir(_emisorId, [(detalles[0].LoteId, 3), (detalles[1].LoteId, 0)]).IsFailure.Should().BeTrue();
        _ = cabecera.Recibir(_emisorId, [(detalles[0].LoteId, 2), (detalles[1].LoteId, 0)]).IsSuccess.Should().BeTrue();
        _ = cabecera.EstadoLogistico.Should().Be(EstadoLogistico.Completada);
    }

    [Fact]
    public void PrepararDespacho_ShouldFail_WhenAlreadyInTransit()
    {
        var transferencia = EnTransito();

        var result = transferencia.PrepararDespacho(ValidDetalles(), DateTimeOffset.UtcNow);

        _ = result.IsFailure.Should().BeTrue();
        _ = result.Error.Code.Should().Be("Transferencia.EstadoLogistico");
    }

    // ── Recibir ──────────────────────────────────────────────────────────────

    [Fact]
    public void Recibir_ShouldFail_WhenEstadoIsNotEnTransito()
    {
        var transferencia = Pendiente();
        var receptorId = Guid.NewGuid();

        var result = transferencia.Recibir(receptorId, []);

        _ = result.IsFailure.Should().BeTrue();
        _ = result.Error.Code.Should().Be("Transferencia.EstadoLogistico");
    }

    [Fact]
    public void Recibir_ShouldFail_WhenEmpleadoReceptorIsEmpty()
    {
        var transferencia = EnTransito();

        var result = transferencia.Recibir(Guid.Empty, []);

        _ = result.IsFailure.Should().BeTrue();
        _ = result.Error.Code.Should().Be("Transferencia.EmpleadoReceptorId");
    }

    [Fact]
    public void Recibir_ShouldFail_WhenLoteDoesNotBelongToTransferencia()
    {
        var transferencia = EnTransito();
        var receptorId = Guid.NewGuid();

        var result = transferencia.Recibir(receptorId, [(Guid.NewGuid(), 5)]);

        _ = result.IsFailure.Should().BeTrue();
        _ = result.Error.Code.Should().Be("Transferencia.Recepcion");
    }

    [Fact]
    public void Recibir_ShouldFail_WhenCantidadRecibidaIsNegative()
    {
        var detalle = DetalleTransferencia.Create(Guid.NewGuid(), 10).Value!;
        var transferencia = EnTransito([detalle]);
        var receptorId = Guid.NewGuid();

        var result = transferencia.Recibir(receptorId, [(detalle.LoteId, -1)]);

        _ = result.IsFailure.Should().BeTrue();
        _ = result.Error.Code.Should().Be("Transferencia.Recepcion");
    }

    [Fact]
    public void Recibir_ShouldFail_WhenCantidadRecibidaExceedsCantidadEnviada()
    {
        var detalle = DetalleTransferencia.Create(Guid.NewGuid(), 10).Value!;
        var transferencia = EnTransito([detalle]);
        var receptorId = Guid.NewGuid();

        var result = transferencia.Recibir(receptorId, [(detalle.LoteId, 15)]); // 15 > 10

        _ = result.IsFailure.Should().BeTrue();
        _ = result.Error.Code.Should().Be("Transferencia.Recepcion");
    }

    [Fact]
    public void Recibir_ShouldSetEstadoCompletada_WhenAllQuantitiesMatch()
    {
        var detalle = DetalleTransferencia.Create(Guid.NewGuid(), 10).Value!;
        var transferencia = EnTransito([detalle]);

        var result = transferencia.Recibir(Guid.NewGuid(), [(detalle.LoteId, 10)]);

        _ = result.IsSuccess.Should().BeTrue();
        _ = transferencia.EstadoLogistico.Should().Be(EstadoLogistico.Completada);
    }

    [Fact]
    public void Recibir_ShouldSetEstadoRecibidaParcial_WhenQuantityIsLess()
    {
        var detalle = DetalleTransferencia.Create(Guid.NewGuid(), 10).Value!;
        var transferencia = EnTransito([detalle]);

        var result = transferencia.Recibir(Guid.NewGuid(), [(detalle.LoteId, 6)]); // 6 < 10

        _ = result.IsSuccess.Should().BeTrue();
        _ = transferencia.EstadoLogistico.Should().Be(EstadoLogistico.Recibida_Parcial);
    }

    // ── Cancelar ─────────────────────────────────────────────────────────────

    [Fact]
    public void Cancelar_ShouldSucceed_WhenEstadoIsIniciada()
    {
        var transferencia = Pendiente();

        var result = transferencia.Cancelar("Motivo");

        _ = result.IsSuccess.Should().BeTrue();
        _ = transferencia.EstadoLogistico.Should().Be(EstadoLogistico.Cancelada);
    }

    [Fact]
    public void Cancelar_ShouldSucceed_WhenEstadoIsAprobada()
    {
        var transferencia = Aceptada();

        var result = transferencia.Cancelar("Motivo");

        _ = result.IsSuccess.Should().BeTrue();
        _ = transferencia.EstadoLogistico.Should().Be(EstadoLogistico.Cancelada);
    }

    [Fact]
    public void Cancelar_ShouldFail_WhenEstadoIsCompletada()
    {
        var detalle = DetalleTransferencia.Create(Guid.NewGuid(), 10).Value!;
        var transferencia = EnTransito([detalle]);
        _ = transferencia.Recibir(Guid.NewGuid(), [(detalle.LoteId, 10)]);

        var result = transferencia.Cancelar("Motivo");

        _ = result.IsFailure.Should().BeTrue();
        _ = result.Error.Code.Should().Be("Transferencia.EstadoLogistico");
    }

    [Fact]
    public void Cancelar_ShouldFail_WhenEstadoIsRecibidaParcial()
    {
        var detalle = DetalleTransferencia.Create(Guid.NewGuid(), 10).Value!;
        var transferencia = EnTransito([detalle]);
        _ = transferencia.Recibir(Guid.NewGuid(), [(detalle.LoteId, 6)]);

        var result = transferencia.Cancelar("Motivo");

        _ = result.IsFailure.Should().BeTrue();
        _ = result.Error.Code.Should().Be("Transferencia.EstadoLogistico");
    }

    [Fact]
    public void Cancelar_ShouldFail_WhenAlreadyCancelada()
    {
        var transferencia = Pendiente();
        _ = transferencia.Cancelar("Motivo");

        var result = transferencia.Cancelar("Motivo");

        _ = result.IsFailure.Should().BeTrue();
        _ = result.Error.Code.Should().Be("Transferencia.EstadoLogistico");
    }
}
