using SOFIA.Domain.Common;
using SOFIA.Domain.Enums;

namespace SOFIA.Domain.Entities;

public sealed class Transferencia : BaseEntity
{
    private readonly List<DetalleTransferencia> _detalles = [];

    private Transferencia() { }

    public Guid SucursalOrigenId { get; private set; }
    public Guid SucursalDestinoId { get; private set; }
    public EstadoLogistico EstadoLogistico { get; private set; }
    public Guid EmpleadoEmisorId { get; private set; }
    public Guid? EmpleadoReceptorId { get; private set; }
    public DateTime? FechaDespacho { get; private set; }
    public Guid? TransferenciaOriginalId { get; private set; }
    public Guid? SucursalIniciadoraId { get; private set; }
    public DateTimeOffset? VenceEl { get; private set; }
    public string? MotivoCierre { get; private set; }

    public EstadoLogistico EstadoAl(DateTimeOffset ahora) => VenceEl <= ahora && EstadoLogistico is EstadoLogistico.Iniciada or EstadoLogistico.Aprobada
        ? EstadoLogistico.Vencida : EstadoLogistico;

    public static Result<Transferencia> Solicitar(Guid origen, Guid destino, Guid iniciadora, Guid empleado, DateTimeOffset ahora)
    {
        if (origen == Guid.Empty || destino == Guid.Empty || origen == destino || empleado == Guid.Empty || (iniciadora != origen && iniciadora != destino))
        {
            return Result.Failure<Transferencia>(Error.Validation("Transferencia.SucursalDestino", "Invalid transfer branches or employee."));
        }

        return Result.Success(new Transferencia
        {
            SucursalOrigenId = origen,
            SucursalDestinoId = destino,
            SucursalIniciadoraId = iniciadora,
            EmpleadoEmisorId = empleado,
            EstadoLogistico = EstadoLogistico.Iniciada,
            VenceEl = ahora.AddHours(48)
        });
    }

    public Result<Transferencia> SolicitarRetorno(Guid sucursal, Guid empleado, DateTimeOffset ahora)
    {
        if (TransferenciaOriginalId.HasValue || sucursal != SucursalDestinoId || EstadoLogistico is not (EstadoLogistico.Completada or EstadoLogistico.Cerrada_Con_Diferencia))
        {
            return Result.Failure<Transferencia>(Error.Validation("Transferencia.RetornoInvalido", "Only a closed delivery may be returned by its destination."));
        }

        var resultado = Solicitar(SucursalDestinoId, SucursalOrigenId, sucursal, empleado, ahora);
        if (resultado.IsFailure)
        {
            return resultado;
        }

        var retorno = resultado.Value!;
        foreach (var original in _detalles.Where(item => item.CantidadRecibida > 0))
        {
            var detalle = DetalleTransferencia.Create(original.LoteId, original.CantidadRecibida!.Value).Value!;
            detalle.SetTransferenciaId(retorno.Id);
            retorno._detalles.Add(detalle);
        }
        if (retorno._detalles.Count == 0)
        {
            return Result.Failure<Transferencia>(Error.Validation("Transferencia.RetornoVacio", "No units were received."));
        }

        retorno.TransferenciaOriginalId = Id;
        return resultado;
    }

    public Result DespacharRetorno(DateTimeOffset ahora)
    {
        if (!TransferenciaOriginalId.HasValue || EstadoAl(ahora) != EstadoLogistico.Aprobada)
        {
            return Result.Failure(Error.Validation("Transferencia.EstadoLogistico", "Return not ready for dispatch."));
        }

        EstadoLogistico = EstadoLogistico.En_Transito;
        FechaDespacho = ahora.UtcDateTime;
        VenceEl = null;
        return Result.Success();
    }

    public Result Reproponer(Guid sucursal, DateTimeOffset ahora)
    {
        if (!SucursalIniciadoraId.HasValue || TransferenciaOriginalId.HasValue || (sucursal != SucursalOrigenId && sucursal != SucursalDestinoId)
            || EstadoAl(ahora) is not (EstadoLogistico.Iniciada or EstadoLogistico.Aprobada))
        {
            return Result.Failure(Error.Validation("Transferencia.EstadoLogistico", "Cannot modify this transfer."));
        }

        SucursalIniciadoraId = sucursal;
        EstadoLogistico = EstadoLogistico.Iniciada;
        VenceEl = ahora.AddHours(48);
        return Result.Success();
    }

    public Result Aceptar(Guid sucursal, DateTimeOffset ahora)
    {
        if (!SucursalIniciadoraId.HasValue || sucursal == SucursalIniciadoraId || (sucursal != SucursalOrigenId && sucursal != SucursalDestinoId))
        {
            return Result.Failure(Error.Forbidden("Transferencia.Forbidden", "Only the counterparty may accept."), 403);
        }
        if (EstadoAl(ahora) != EstadoLogistico.Iniciada)
        {
            return Result.Failure(Error.Validation("Transferencia.EstadoLogistico", "Transfer is no longer pending."));
        }
        EstadoLogistico = EstadoLogistico.Aprobada;
        VenceEl = ahora.AddHours(24);
        return Result.Success();
    }

    public Result PrepararDespacho(List<DetalleTransferencia> detalles, DateTimeOffset ahora)
    {
        if (EstadoAl(ahora) != EstadoLogistico.Aprobada || detalles.Count == 0 || _detalles.Count != 0 || detalles.Select(linea => linea.LoteId).Distinct().Count() != detalles.Count)
        {
            return Result.Failure(Error.Validation("Transferencia.EstadoLogistico", "Cannot dispatch this transfer."));
        }
        foreach (var detalle in detalles)
        {
            detalle.SetTransferenciaId(Id);
            _detalles.Add(detalle);
        }
        EstadoLogistico = EstadoLogistico.En_Transito;
        FechaDespacho = ahora.UtcDateTime;
        VenceEl = null;
        return Result.Success();
    }

    public Result CerrarDiferencia(Guid sucursal, string motivo)
    {
        if (sucursal != SucursalOrigenId || EstadoLogistico != EstadoLogistico.Recibida_Parcial || string.IsNullOrWhiteSpace(motivo) || motivo.Trim().Length > 500)
        {
            return Result.Failure(Error.Validation("Transferencia.CierreInvalido", "A partial receipt and a reason from the origin branch are required."));
        }
        EstadoLogistico = EstadoLogistico.Cerrada_Con_Diferencia;
        MotivoCierre = motivo.Trim();
        return Result.Success();
    }
    public DateTime? FechaRecepcion { get; private set; }

    // Concurrency token: receive and cancel cannot both succeed from the same in-transit read
    public byte[] RowVersion { get; private set; } = [];

    // Navigation Properties
    public Sucursal? SucursalOrigen { get; }
    public Sucursal? SucursalDestino { get; }
    public Empleado? EmpleadoEmisor { get; }
    public Empleado? EmpleadoReceptor { get; }

    public IReadOnlyCollection<DetalleTransferencia> Detalles => _detalles.AsReadOnly();

    public static Result<Transferencia> Create(
        Guid sucursalOrigenId,
        Guid sucursalDestinoId,
        Guid empleadoEmisorId,
        List<DetalleTransferencia> detalles)
    {
        if (sucursalOrigenId == Guid.Empty)
        {
            return Result.Failure<Transferencia>(Error.Validation("Transferencia.SucursalOrigenId", "Sucursal de origen es requerida."));
        }

        if (sucursalDestinoId == Guid.Empty)
        {
            return Result.Failure<Transferencia>(Error.Validation("Transferencia.SucursalDestinoId", "Sucursal de destino es requerida."));
        }

        if (sucursalOrigenId == sucursalDestinoId)
        {
            return Result.Failure<Transferencia>(Error.Validation("Transferencia.SucursalDestinoId", "La sucursal de destino debe ser diferente de la sucursal de origen."));
        }

        if (empleadoEmisorId == Guid.Empty)
        {
            return Result.Failure<Transferencia>(Error.Validation("Transferencia.EmpleadoEmisorId", "Empleado emisor es requerido."));
        }

        if (detalles == null || detalles.Count == 0)
        {
            return Result.Failure<Transferencia>(Error.Validation("Transferencia.Detalles", "Transfer must contain at least one detail."));
        }

        var transferencia = new Transferencia
        {
            SucursalOrigenId = sucursalOrigenId,
            SucursalDestinoId = sucursalDestinoId,
            EmpleadoEmisorId = empleadoEmisorId,
            EstadoLogistico = EstadoLogistico.Iniciada,
            FechaDespacho = DateTime.UtcNow // Se inicializa a la fecha actual para cumplir con NOT NULL
        };

        foreach (var detalle in detalles)
        {
            detalle.SetTransferenciaId(transferencia.Id);
            transferencia._detalles.Add(detalle);
        }

        return Result.Success(transferencia);
    }

    public Result Aprobar()
    {
        if (EstadoLogistico != EstadoLogistico.Iniciada)
        {
            return Result.Failure(Error.Validation("Transferencia.EstadoLogistico", "Solo se pueden aprobar transferencias en estado Iniciada."));
        }

        EstadoLogistico = EstadoLogistico.Aprobada;
        return Result.Success();
    }

    public Result Despachar()
    {
        if (EstadoLogistico is not (EstadoLogistico.Iniciada or EstadoLogistico.Aprobada))
        {
            return Result.Failure(Error.Validation("Transferencia.EstadoLogistico", "Solo se pueden despachar transferencias en estado Iniciada o Aprobada."));
        }

        EstadoLogistico = EstadoLogistico.En_Transito;
        FechaDespacho = DateTime.UtcNow;
        return Result.Success();
    }

    public Result Recibir(Guid empleadoReceptorId, List<(Guid LoteId, decimal CantidadRecibida)> recepciones)
    {
        if (EstadoLogistico is not (EstadoLogistico.En_Transito or EstadoLogistico.Recibida_Parcial))
        {
            return Result.Failure(Error.Validation("Transferencia.EstadoLogistico", "Transfer cannot receive more stock."));
        }
        if (empleadoReceptorId == Guid.Empty)
        {
            return Result.Failure(Error.Validation("Transferencia.EmpleadoReceptorId", "Receiving employee is required."));
        }
        var cantidades = new Dictionary<Guid, decimal>();
        foreach (var (lote, cantidad) in recepciones)
        {
            if (cantidad < 0 || decimal.Round(cantidad, 4) != cantidad || !cantidades.TryAdd(lote, cantidad))
            {
                return Result.Failure(Error.Validation("Transferencia.Recepcion", "Repeated lot or invalid quantity."));
            }
        }
        if (_detalles.Select(detalle => detalle.LoteId).Distinct().Count() != _detalles.Count || cantidades.Count != _detalles.Count || _detalles.Exists(detalle => !cantidades.TryGetValue(detalle.LoteId, out var cantidad)
            || cantidad > detalle.CantidadEnviada - (detalle.CantidadRecibida ?? 0)))
        {
            return Result.Failure(Error.Validation("Transferencia.Recepcion", "Report every lot once and do not exceed the pending quantity."));
        }
        foreach (var detalle in _detalles)
        {
            detalle.RegistrarRecepcion((detalle.CantidadRecibida ?? 0) + cantidades[detalle.LoteId]);
        }
        EmpleadoReceptorId = empleadoReceptorId;
        FechaRecepcion = DateTime.UtcNow;
        EstadoLogistico = _detalles.TrueForAll(detalle => detalle.CantidadRecibida == detalle.CantidadEnviada) ? EstadoLogistico.Completada : EstadoLogistico.Recibida_Parcial;
        return Result.Success();
    }

    public Result Cancelar(string? motivo = null)
    {
        if (EstadoAl(DateTimeOffset.UtcNow) is not (EstadoLogistico.Iniciada or EstadoLogistico.Aprobada))
        {
            return Result.Failure(Error.Validation("Transferencia.EstadoLogistico", $"No se puede cancelar una transferencia en estado {EstadoLogistico}."));
        }

        if (SucursalIniciadoraId.HasValue && (string.IsNullOrWhiteSpace(motivo) || motivo.Trim().Length > 500))
        {
            return Result.Failure(Error.Validation("Transferencia.Motivo", "Reason is required."));
        }

        MotivoCierre = motivo?.Trim();
        VenceEl = null;
        EstadoLogistico = EstadoLogistico.Cancelada;
        return Result.Success();
    }
}
