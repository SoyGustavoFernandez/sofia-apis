using SOFIA.Domain.Common;

namespace SOFIA.Domain.Entities;

// Reorder point of one product in one branch, in base units
public sealed class StockMinimo : BaseEntity
{
    public const decimal PorDefecto = 10m;
    public const decimal Maximo = 9_999_999m;

    private StockMinimo() { }

    public Guid SucursalId { get; private set; }
    public Guid ProductoId { get; private set; }
    public decimal Minimo { get; private set; }

    public static Result<StockMinimo> Create(Guid sucursalId, Guid productoId, decimal minimo)
    {
        if (sucursalId == Guid.Empty || productoId == Guid.Empty)
        {
            return Result.Failure<StockMinimo>(Error.Validation("StockMinimo.Producto", "Branch and product are required."));
        }

        var entity = new StockMinimo { SucursalId = sucursalId, ProductoId = productoId };
        var result = entity.Cambiar(minimo);
        return result.IsSuccess ? Result.Success(entity) : Result.Failure<StockMinimo>(result.Error);
    }

    public Result Cambiar(decimal minimo)
    {
        if (minimo is < 0 or > Maximo)
        {
            return Result.Failure(Error.Validation("StockMinimo.Minimo", "The minimum stock is out of range."));
        }

        Minimo = minimo;
        return Result.Success();
    }
}
