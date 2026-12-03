using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Transferencias;

internal static class LineaSolicitudFactory
{
    public static async Task<Result<LineaSolicitudTransferencia>> CrearAsync(IApplicationDbContext context, Guid transferenciaId, CantidadPresentacionDto item, CancellationToken cancellationToken)
    {
        if (item.PresentacionId is null)
        {
            return await context.Medicamentos.AnyAsync(medicamento => medicamento.Id == item.ProductoId, cancellationToken)
                ? LineaSolicitudTransferencia.CrearEnUnidadBase(transferenciaId, item.ProductoId, item.Cantidad)
                : Result.Failure<LineaSolicitudTransferencia>(Error.NotFound("Transferencia.ProductoNotFound", "Product not found."));
        }

        var presentacion = await context.PresentacionesVenta.SingleOrDefaultAsync(pres => pres.Id == item.PresentacionId && pres.ProductoId == item.ProductoId, cancellationToken);
        return presentacion is null
            ? Result.Failure<LineaSolicitudTransferencia>(Error.NotFound("Transferencia.PresentacionNotFound", "Presentation not found."))
            : LineaSolicitudTransferencia.Crear(transferenciaId, presentacion, item.Cantidad);
    }
}
