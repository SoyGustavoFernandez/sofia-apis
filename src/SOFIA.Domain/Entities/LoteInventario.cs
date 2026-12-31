using SOFIA.Domain.Common;

namespace SOFIA.Domain.Entities;

public sealed class LoteInventario : BaseEntity
{
    private LoteInventario() { }

    public Guid ProductoId { get; private set; }
    public string NumeroLoteMfr { get; private set; } = string.Empty;
    public DateTimeOffset? FechaFabricacion { get; private set; }
    public DateTimeOffset FechaCaducidad { get; private set; }

    // Backs a product sold before its inventory is loaded: no real batch, expiry or quantity behind it
    public bool SinControlStock { get; private set; }

    public const string NumeroSinControl = "SIN-CONTROL";

    // Large enough to never run out, so sales, voids and returns move stock the same way as for any lot
    public const decimal CantidadSinControl = 10_000_000m;

    public static LoteInventario CrearSinControl(Guid productoId) => new()
    {
        ProductoId = productoId,
        NumeroLoteMfr = NumeroSinControl,
        FechaCaducidad = new DateTimeOffset(2999, 12, 31, 0, 0, 0, TimeSpan.Zero),
        SinControlStock = true
    };

    // Navigation Property
    public Medicamento? Producto { get; }

    public static Result<LoteInventario> Create(
        Guid productoId,
        string numeroLoteMfr,
        DateTimeOffset? fechaFabricacion,
        DateTimeOffset fechaCaducidad)
    {
        if (productoId == Guid.Empty)
        {
            return Result.Failure<LoteInventario>(Error.Validation("LoteInventario.ProductoId", "Producto ID is required."));
        }

        if (string.IsNullOrWhiteSpace(numeroLoteMfr))
        {
            return Result.Failure<LoteInventario>(Error.Validation("LoteInventario.NumeroLoteMfr", "Batch Number (Mfr) is required."));
        }

        if (numeroLoteMfr.Length > 100)
        {
            return Result.Failure<LoteInventario>(Error.Validation("LoteInventario.NumeroLoteMfr", "Batch Number must not exceed 100 characters."));
        }

        if (CaducidadVencida(fechaCaducidad, DateTimeOffset.UtcNow))
        {
            return Result.Failure<LoteInventario>(Error.Validation("LoteInventario.FechaCaducidad", "Expiration date cannot be in the past."));
        }

        if (fechaFabricacion.HasValue && fechaFabricacion.Value > DateTimeOffset.UtcNow)
        {
            return Result.Failure<LoteInventario>(Error.Validation("LoteInventario.FechaFabricacion", "Manufacture date cannot be in the future."));
        }

        if (fechaFabricacion.HasValue && fechaFabricacion.Value > fechaCaducidad)
        {
            return Result.Failure<LoteInventario>(Error.Validation("LoteInventario.FechaFabricacion", "Manufacture date cannot be after expiration date."));
        }

        return Result.Success(new LoteInventario
        {
            ProductoId = productoId,
            NumeroLoteMfr = numeroLoteMfr,
            FechaFabricacion = fechaFabricacion,
            FechaCaducidad = fechaCaducidad
        });
    }

    public Result Update(
        string numeroLoteMfr,
        DateTimeOffset? fechaFabricacion,
        DateTimeOffset fechaCaducidad)
    {
        if (string.IsNullOrWhiteSpace(numeroLoteMfr))
        {
            return Result.Failure(Error.Validation("LoteInventario.NumeroLoteMfr", "Batch Number (Mfr) is required."));
        }

        if (numeroLoteMfr.Length > 100)
        {
            return Result.Failure(Error.Validation("LoteInventario.NumeroLoteMfr", "Batch Number must not exceed 100 characters."));
        }

        if (CaducidadVencida(fechaCaducidad, DateTimeOffset.UtcNow))
        {
            return Result.Failure(Error.Validation("LoteInventario.FechaCaducidad", "Expiration date cannot be in the past."));
        }

        if (fechaFabricacion.HasValue && fechaFabricacion.Value > DateTimeOffset.UtcNow)
        {
            return Result.Failure(Error.Validation("LoteInventario.FechaFabricacion", "Manufacture date cannot be in the future."));
        }

        NumeroLoteMfr = numeroLoteMfr;
        FechaFabricacion = fechaFabricacion;
        FechaCaducidad = fechaCaducidad;

        return Result.Success();
    }

    // A lot sells through the end of its expiry day: it expires one day after the stored instant, in its own offset.
    public static DateTimeOffset UltimaCaducidadVencida(DateTimeOffset ahora) => ahora.AddDays(-1);

    public static bool CaducidadVencida(DateTimeOffset fechaCaducidad, DateTimeOffset ahora) => fechaCaducidad <= UltimaCaducidadVencida(ahora);

    public bool EstaVencido(DateTimeOffset ahora) => CaducidadVencida(FechaCaducidad, ahora);
}
