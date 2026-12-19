namespace SOFIA.Domain.Entities;

// AI readings a company used in one period; written only through atomic SQL statements
public sealed class LecturaIaPeriodo
{
    public Guid EmpresaId { get; init; }
    public DateTimeOffset PeriodoInicio { get; init; }
    public int Cantidad { get; init; }
}
