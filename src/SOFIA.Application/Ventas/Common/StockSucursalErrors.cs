using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Domain.Common;

namespace SOFIA.Application.Ventas.Common;

public static class StockSucursalErrors
{
    public const string SinRegistroCode = "Stock.SinRegistro";

    // Units must never vanish: a missing branch row is fixed by hand, so the message names the lot
    public static async Task<Error> SinRegistroAsync(IApplicationDbContext context, Guid loteId, CancellationToken cancellationToken)
    {
        var lote = await (
            from l in context.LotesInventario
            join m in context.Medicamentos on l.ProductoId equals m.Id
            where l.Id == loteId
            select l.NumeroLoteMfr + " (" + m.NombreComercial + ")")
            .FirstOrDefaultAsync(cancellationToken) ?? loteId.ToString();

        return Error.Validation(SinRegistroCode, $"Lot {lote} has no stock record in this branch.") with
        {
            Params = new Dictionary<string, string> { ["lote"] = lote }
        };
    }
}
