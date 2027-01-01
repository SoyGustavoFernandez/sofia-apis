using SOFIA.Domain.Common;
using SOFIA.Domain.Enums;

namespace SOFIA.Domain.Entities;

public sealed record LineaOrdenCompra(
    Guid ProductoId,
    string ProductoNombre,
    Guid? PresentacionId,
    string UnidadDescripcion,
    decimal FactorUnidadBase,
    decimal Cantidad,
    decimal CostoUnitarioBaseEsperado);

public sealed record LineaRecepcion(Guid OrdenDetalleId, Guid LoteId, decimal Cantidad, decimal CostoUnitarioBase);

public sealed class OrdenCompra : BaseEntity
{
    public const int NotasMaxLength = 500;
    public const int DocumentoMaxLength = 50;
    public const decimal CantidadBaseMaxima = 9_999_999m;

    private readonly List<OrdenCompraDetalle> _detalles = [];
    private readonly List<RecepcionCompra> _recepciones = [];

    private OrdenCompra() { }

    public int Numero { get; private set; }
    public Guid SucursalId { get; private set; }
    public Guid ProveedorId { get; private set; }
    public Guid EmpleadoId { get; private set; }
    public EstadoOrdenCompra Estado { get; private set; }
    public DateOnly? FechaEntregaEsperada { get; private set; }
    public DateTimeOffset? FechaEnvio { get; private set; }
    public DateTimeOffset? FechaCierre { get; private set; }
    public string? Notas { get; private set; }

    // Concurrency token: two receptions from the same read cannot both add stock
    public byte[] RowVersion { get; private set; } = [];

    public Sucursal? Sucursal { get; }
    public ProveedorDistribuidor? Proveedor { get; }

    public IReadOnlyCollection<OrdenCompraDetalle> Detalles => _detalles.AsReadOnly();
    public IReadOnlyCollection<RecepcionCompra> Recepciones => _recepciones.AsReadOnly();

    public static string FormatearNumero(int numero) => $"OC-{numero:D6}";

    // Only orders that will receive nothing else say anything about the supplier
    public static readonly EstadoOrdenCompra[] EstadosCalificables = [EstadoOrdenCompra.Recibida, EstadoOrdenCompra.CerradaConFaltantes];

    public static Result<OrdenCompra> Create(
        int numero,
        Guid sucursalId,
        Guid proveedorId,
        Guid empleadoId,
        DateOnly? fechaEntregaEsperada,
        string? notas,
        IReadOnlyList<LineaOrdenCompra> lineas)
    {
        if (numero <= 0 || empleadoId == Guid.Empty)
        {
            return Result.Failure<OrdenCompra>(Error.Validation("OrdenCompra.Numero", "A number and an employee are required."));
        }

        var orden = new OrdenCompra { Numero = numero, EmpleadoId = empleadoId, Estado = EstadoOrdenCompra.Borrador };
        var result = orden.Aplicar(sucursalId, proveedorId, fechaEntregaEsperada, notas, lineas);
        return result.IsSuccess ? Result.Success(orden) : Result.Failure<OrdenCompra>(result.Error);
    }

    public Result Editar(Guid sucursalId, Guid proveedorId, DateOnly? fechaEntregaEsperada, string? notas, IReadOnlyList<LineaOrdenCompra> lineas) =>
        Estado != EstadoOrdenCompra.Borrador
            ? EstadoInvalido("Only a draft order can be edited.")
            : Aplicar(sucursalId, proveedorId, fechaEntregaEsperada, notas, lineas);

    public Result Enviar(DateTimeOffset ahora)
    {
        if (Estado != EstadoOrdenCompra.Borrador)
        {
            return EstadoInvalido("Only a draft order can be sent.");
        }

        Estado = EstadoOrdenCompra.Enviada;
        FechaEnvio = ahora;
        return Result.Success();
    }

    public Result Anular(DateTimeOffset ahora)
    {
        if (Estado is not (EstadoOrdenCompra.Borrador or EstadoOrdenCompra.Enviada))
        {
            return EstadoInvalido("An order with received units cannot be voided.");
        }

        Estado = EstadoOrdenCompra.Anulada;
        FechaCierre = ahora;
        return Result.Success();
    }

    public Result CerrarConFaltantes(DateTimeOffset ahora)
    {
        if (Estado is not (EstadoOrdenCompra.Enviada or EstadoOrdenCompra.RecibidaParcial))
        {
            return EstadoInvalido("Only a sent or partially received order can be closed.");
        }

        Estado = EstadoOrdenCompra.CerradaConFaltantes;
        FechaCierre = ahora;
        return Result.Success();
    }

    public Result<RecepcionCompra> Recibir(Guid empleadoId, string? documento, IReadOnlyList<LineaRecepcion> lineas, DateTimeOffset ahora)
    {
        if (Estado is not (EstadoOrdenCompra.Enviada or EstadoOrdenCompra.RecibidaParcial))
        {
            return Result.Failure<RecepcionCompra>(EstadoInvalido("Only a sent order can be received.").Error);
        }

        if (empleadoId == Guid.Empty || lineas.Count == 0 || documento?.Length > DocumentoMaxLength)
        {
            return Result.Failure<RecepcionCompra>(Error.Validation("OrdenCompra.Recepcion.Invalida", "An employee and at least one received line are required."));
        }

        var recepcion = RecepcionCompra.Create(Id, empleadoId, documento, ahora);
        foreach (var linea in lineas)
        {
            var detalle = _detalles.Find(d => d.Id == linea.OrdenDetalleId);
            if (detalle is null || linea.Cantidad <= 0 || linea.CostoUnitarioBase < 0 || linea.LoteId == Guid.Empty)
            {
                return Result.Failure<RecepcionCompra>(Error.Validation("OrdenCompra.Recepcion.Invalida", "A received line does not match the order."));
            }

            detalle.RegistrarRecepcion(linea.Cantidad);
            recepcion.Agregar(detalle, linea);
        }

        _recepciones.Add(recepcion);
        var completa = _detalles.TrueForAll(d => d.CantidadRecibida >= d.Cantidad);
        Estado = completa ? EstadoOrdenCompra.Recibida : EstadoOrdenCompra.RecibidaParcial;
        FechaCierre = completa ? ahora : null;
        return Result.Success(recepcion);
    }

    private Result Aplicar(Guid sucursalId, Guid proveedorId, DateOnly? fechaEntregaEsperada, string? notas, IReadOnlyList<LineaOrdenCompra> lineas)
    {
        if (sucursalId == Guid.Empty || proveedorId == Guid.Empty)
        {
            return Result.Failure(Error.Validation("OrdenCompra.Proveedor", "Branch and supplier are required."));
        }

        if (notas?.Length > NotasMaxLength)
        {
            return Result.Failure(Error.Validation("OrdenCompra.Notas", "Notes are too long."));
        }

        if (lineas.Count == 0 || lineas.Select(l => l.ProductoId).Distinct().Count() != lineas.Count)
        {
            return Result.Failure(Error.Validation("OrdenCompra.Lineas", "At least one line is required and each product goes once."));
        }

        if (lineas.Any(l => l.Cantidad <= 0 || l.FactorUnidadBase <= 0 || l.CostoUnitarioBaseEsperado < 0 || l.Cantidad * l.FactorUnidadBase > CantidadBaseMaxima))
        {
            return Result.Failure(Error.Validation("OrdenCompra.Cantidad", "A line has an invalid quantity."));
        }

        SucursalId = sucursalId;
        ProveedorId = proveedorId;
        FechaEntregaEsperada = fechaEntregaEsperada;
        Notas = string.IsNullOrWhiteSpace(notas) ? null : notas.Trim();
        _detalles.Clear();
        _detalles.AddRange(lineas.Select(l => OrdenCompraDetalle.Create(Id, l)));
        return Result.Success();
    }

    private static Result EstadoInvalido(string mensaje) =>
        Result.Failure(Error.Conflict("OrdenCompra.Estado.Invalido", mensaje), 409);
}
