using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Domain.Common;

namespace SOFIA.Application.Inventarios.Commands.DeleteLote;

public class DeleteLoteInventarioHandler(IApplicationDbContext context)
    : IRequestHandler<DeleteLoteInventarioCommand, Result>
{
    public async Task<Result> Handle(DeleteLoteInventarioCommand request, CancellationToken cancellationToken)
    {
        var entity = await context.LotesInventario
            .FirstOrDefaultAsync(x => x.Id == request.Id && !x.IsDeleted, cancellationToken);

        if (entity is null)
        {
            return Result.Failure(Error.NotFound("LoteInventario.NotFound", "The specified batch does not exist."), 404);
        }

        if (await EstaEnUsoAsync(request.Id, cancellationToken))
        {
            return Result.Failure(
                Error.Conflict("LoteInventario.InUse", "Cannot delete a batch referenced by stock, sales, transfers, quarantine, immunizations, compounding or service appointments."),
                409);
        }

        _ = context.LotesInventario.Remove(entity);
        _ = await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    private async Task<bool> EstaEnUsoAsync(Guid loteId, CancellationToken ct) =>
        await context.LotesEnSucursal.AnyAsync(i => i.LoteId == loteId && !i.IsDeleted, ct)
        || await context.DetallesVenta.AnyAsync(d => d.LoteId == loteId && !d.IsDeleted, ct)
        || await context.DetallesTransferencia.AnyAsync(d => d.LoteId == loteId && !d.IsDeleted, ct)
        || await context.DigemidInventarioCuarentena.AnyAsync(q => q.LoteId == loteId && !q.IsDeleted, ct)
        || await context.ServiciosClinicosInmunizacion.AnyAsync(i => i.LoteId == loteId && !i.IsDeleted, ct)
        || await context.MagistralesConsumosInsumo.AnyAsync(c => c.LoteMateriaPrimaId == loteId && !c.IsDeleted, ct)
        || await context.MagistralesOrdenesProduccion.AnyAsync(o => o.LoteGeneradoId == loteId && !o.IsDeleted, ct)
        || await context.CitasServicio.AnyAsync(c => c.LoteId == loteId && !c.IsDeleted, ct);
}
