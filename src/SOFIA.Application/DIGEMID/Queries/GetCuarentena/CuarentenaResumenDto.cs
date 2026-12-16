namespace SOFIA.Application.DIGEMID.Queries.GetCuarentena;

public record CuarentenaResumenDto(
    Guid Id,
    Guid SucursalId,
    string SucursalNombre,
    Guid LoteId,
    string NumeroLote,
    string ProductoNombre,
    DateTimeOffset? FechaCaducidad,
    decimal CantidadAislada,
    string MotivoAislamiento,
    string EstadoResolucion,
    DateTime FechaIngresoCuarentena,
    bool EsDevolucion);
