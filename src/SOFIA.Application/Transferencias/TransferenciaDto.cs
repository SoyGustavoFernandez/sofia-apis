namespace SOFIA.Application.Transferencias;

public record TransferenciaDto(
    Guid Id,
    Guid SucursalOrigenId,
    string SucursalOrigenNombre,
    Guid SucursalDestinoId,
    string SucursalDestinoNombre,
    string EstadoLogistico,
    Guid EmpleadoEmisorId,
    string EmpleadoEmisorNombre,
    Guid? EmpleadoReceptorId,
    string? EmpleadoReceptorNombre,
    DateTime? FechaDespacho,
    DateTime? FechaRecepcion,
    List<DetalleTransferenciaDto> Detalles,
    Guid? SucursalIniciadoraId = null,
    DateTimeOffset? VenceEl = null,
    string? MotivoCierre = null,
    List<LineaSolicitadaDto>? Solicitud = null, Guid? TransferenciaOriginalId = null, Guid? RetornoId = null, string? EstadoRetorno = null);

public sealed record LineaSolicitadaDto(Guid ProductoId, Guid? PresentacionId, string Producto, string Presentacion, decimal UnidadesPorPresentacion, decimal Solicitada, decimal Aceptada);
