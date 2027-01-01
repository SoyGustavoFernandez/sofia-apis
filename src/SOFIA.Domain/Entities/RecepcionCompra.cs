using SOFIA.Domain.Common;

namespace SOFIA.Domain.Entities;

public sealed class RecepcionCompra : BaseEntity
{
    private readonly List<RecepcionCompraDetalle> _detalles = [];

    private RecepcionCompra() { }

    public Guid OrdenId { get; private set; }
    public Guid EmpleadoId { get; private set; }
    public string? Documento { get; private set; }
    public DateTimeOffset Fecha { get; private set; }

    public IReadOnlyCollection<RecepcionCompraDetalle> Detalles => _detalles.AsReadOnly();

    internal static RecepcionCompra Create(Guid ordenId, Guid empleadoId, string? documento, DateTimeOffset fecha) => new()
    {
        OrdenId = ordenId,
        EmpleadoId = empleadoId,
        Documento = string.IsNullOrWhiteSpace(documento) ? null : documento.Trim(),
        Fecha = fecha
    };

    internal void Agregar(OrdenCompraDetalle detalle, LineaRecepcion linea) =>
        _detalles.Add(RecepcionCompraDetalle.Create(Id, detalle, linea));
}
