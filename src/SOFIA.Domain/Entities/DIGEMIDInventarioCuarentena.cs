using SOFIA.Domain.Common;
using SOFIA.Domain.Enums;

namespace SOFIA.Domain.Entities;

public sealed class DigemidInventarioCuarentena : BaseEntity
{
    private DigemidInventarioCuarentena() { }

    public Guid SucursalId { get; private set; }
    public Guid LoteId { get; private set; }
    public Guid? DetalleDevId { get; private set; }
    public decimal CantidadAislada { get; private set; }
    public string MotivoAislamiento { get; private set; } = string.Empty;
    public DateTime FechaIngresoCuarentena { get; private set; }
    public string EstadoResolucion { get; private set; } = string.Empty;
    public Guid EmpleadoRegistraId { get; private set; }

    // Navigation Properties
    public Sucursal? Sucursal { get; }
    public LoteInventario? Lote { get; }
    public Empleado? EmpleadoRegistra { get; }

    // The retained units went back to the supplier
    public void MarcarDevuelto() => EstadoResolucion = EstadoResolucionCuarentena.Devuelto;

    public static Result<DigemidInventarioCuarentena> Create(
        Guid sucursalId,
        Guid loteId,
        Guid? detalleDevId,
        decimal cantidadAislada,
        string motivoAislamiento,
        string estadoResolucion,
        Guid empleadoRegistraId,
        DateTime? fechaIngresoCuarentena = null)
    {
        if (sucursalId == Guid.Empty)
        {
            return Result.Failure<DigemidInventarioCuarentena>(Error.Validation("DigemidInventarioCuarentena.SucursalId", "Sucursal ID is required."));
        }

        if (loteId == Guid.Empty)
        {
            return Result.Failure<DigemidInventarioCuarentena>(Error.Validation("DigemidInventarioCuarentena.LoteId", "Lote ID is required."));
        }

        if (empleadoRegistraId == Guid.Empty)
        {
            return Result.Failure<DigemidInventarioCuarentena>(Error.Validation("DigemidInventarioCuarentena.EmpleadoRegistraId", "Empleado Registra ID is required."));
        }

        if (cantidadAislada <= 0)
        {
            return Result.Failure<DigemidInventarioCuarentena>(Error.Validation("DigemidInventarioCuarentena.CantidadAislada", "Cantidad Aislada must be greater than zero."));
        }

        if (string.IsNullOrWhiteSpace(motivoAislamiento))
        {
            return Result.Failure<DigemidInventarioCuarentena>(Error.Validation("DigemidInventarioCuarentena.MotivoAislamiento", "Motivo Aislamiento is required."));
        }

        if (motivoAislamiento.Length > 50)
        {
            return Result.Failure<DigemidInventarioCuarentena>(Error.Validation("DigemidInventarioCuarentena.MotivoAislamiento", "Motivo Aislamiento must not exceed 50 characters."));
        }

        if (string.IsNullOrWhiteSpace(estadoResolucion))
        {
            return Result.Failure<DigemidInventarioCuarentena>(Error.Validation("DigemidInventarioCuarentena.EstadoResolucion", "Estado Resolucion is required."));
        }

        if (!EstadoResolucionCuarentena.EsValido(estadoResolucion))
        {
            return Result.Failure<DigemidInventarioCuarentena>(Error.Validation("DigemidInventarioCuarentena.EstadoResolucion", "Estado Resolucion must be one of: Retenido, Liberado, Destruido, Devuelto."));
        }

        return Result.Success(new DigemidInventarioCuarentena
        {
            SucursalId = sucursalId,
            LoteId = loteId,
            DetalleDevId = detalleDevId,
            CantidadAislada = cantidadAislada,
            MotivoAislamiento = motivoAislamiento,
            FechaIngresoCuarentena = fechaIngresoCuarentena ?? DateTime.UtcNow,
            EstadoResolucion = estadoResolucion,
            EmpleadoRegistraId = empleadoRegistraId
        });
    }

    // A record is resolved once and whole
    public Result Resolver(string resolucion)
    {
        if (EstadoResolucion != EstadoResolucionCuarentena.Retenido)
        {
            return Result.Failure(Error.Conflict("DigemidInventarioCuarentena.YaResuelto", "The quarantine record is already resolved."));
        }

        if (resolucion == EstadoResolucionCuarentena.Retenido || !EstadoResolucionCuarentena.EsValido(resolucion))
        {
            return Result.Failure(Error.Validation("DigemidInventarioCuarentena.EstadoResolucion", "Estado Resolucion must be one of: Liberado, Destruido, Devuelto."));
        }

        EstadoResolucion = resolucion;
        return Result.Success();
    }

    public Result Update(
        Guid sucursalId,
        Guid loteId,
        Guid? detalleDevId,
        decimal cantidadAislada,
        string motivoAislamiento,
        string estadoResolucion,
        Guid empleadoRegistraId)
    {
        if (sucursalId == Guid.Empty)
        {
            return Result.Failure(Error.Validation("DigemidInventarioCuarentena.SucursalId", "Sucursal ID is required."));
        }

        if (loteId == Guid.Empty)
        {
            return Result.Failure(Error.Validation("DigemidInventarioCuarentena.LoteId", "Lote ID is required."));
        }

        if (empleadoRegistraId == Guid.Empty)
        {
            return Result.Failure(Error.Validation("DigemidInventarioCuarentena.EmpleadoRegistraId", "Empleado Registra ID is required."));
        }

        if (cantidadAislada <= 0)
        {
            return Result.Failure(Error.Validation("DigemidInventarioCuarentena.CantidadAislada", "Cantidad Aislada must be greater than zero."));
        }

        if (string.IsNullOrWhiteSpace(motivoAislamiento))
        {
            return Result.Failure(Error.Validation("DigemidInventarioCuarentena.MotivoAislamiento", "Motivo Aislamiento is required."));
        }

        if (motivoAislamiento.Length > 50)
        {
            return Result.Failure(Error.Validation("DigemidInventarioCuarentena.MotivoAislamiento", "Motivo Aislamiento must not exceed 50 characters."));
        }

        if (string.IsNullOrWhiteSpace(estadoResolucion))
        {
            return Result.Failure(Error.Validation("DigemidInventarioCuarentena.EstadoResolucion", "Estado Resolucion is required."));
        }

        if (!EstadoResolucionCuarentena.EsValido(estadoResolucion))
        {
            return Result.Failure(Error.Validation("DigemidInventarioCuarentena.EstadoResolucion", "Estado Resolucion must be one of: Retenido, Liberado, Destruido, Devuelto."));
        }

        SucursalId = sucursalId;
        LoteId = loteId;
        DetalleDevId = detalleDevId;
        CantidadAislada = cantidadAislada;
        MotivoAislamiento = motivoAislamiento;
        EstadoResolucion = estadoResolucion;
        EmpleadoRegistraId = empleadoRegistraId;

        return Result.Success();
    }
}
