using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Extensions;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Ventas.Common;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;

namespace SOFIA.Application.DIGEMID.Commands.ResolverCuarentena;

public class ResolverCuarentenaCommandHandler(IApplicationDbContext dbContext, ISucursalAccess sucursalAccess)
    : IRequestHandler<ResolverCuarentenaCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(ResolverCuarentenaCommand request, CancellationToken cancellationToken)
    {
        var allowed = await sucursalAccess.GetAllowedSucursalesAsync(cancellationToken);
        var registros = await dbContext.DigemidInventarioCuarentena
            .Where(q => request.RegistroIds.Contains(q.Id))
            .WhereSucursalIn(q => q.SucursalId, allowed)
            .ToListAsync(cancellationToken);

        if (registros.Count != request.RegistroIds.Count)
        {
            return Result.Failure<Guid>(Error.NotFound("DigemidInventarioCuarentena.NotFound", "A quarantine record does not exist."), 404);
        }

        foreach (var registro in registros)
        {
            var resolucion = registro.Resolver(request.Resolucion);
            if (resolucion.IsFailure)
            {
                return Result.Failure<Guid>(resolucion.Error, 409);
            }
        }

        var stockResult = await AdjustStockAsync(registros, request.Resolucion, cancellationToken);
        if (stockResult.IsFailure)
        {
            return Result.Failure<Guid>(stockResult.Error, 409);
        }

        if (request.Resolucion == EstadoResolucionCuarentena.Destruido)
        {
            var actaResult = await AddActaAsync(request.Acta!, registros, cancellationToken);
            if (actaResult.IsFailure)
            {
                return Result.Failure<Guid>(actaResult.Error, actaResult.StatusCode);
            }
        }

        _ = await dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success(request.RegistroIds[0]);
    }

    // Returned units left the stock when sold, so releasing adds them back; units isolated in place leave it when destroyed or sent back
    private async Task<Result> AdjustStockAsync(List<DigemidInventarioCuarentena> registros, string resolucion, CancellationToken cancellationToken)
    {
        var liberado = resolucion == EstadoResolucionCuarentena.Liberado;
        var movimientos = registros
            .Where(q => liberado == (q.DetalleDevId is not null))
            .GroupBy(q => (q.SucursalId, q.LoteId));

        foreach (var movimiento in movimientos)
        {
            var (sucursalId, loteId) = movimiento.Key;
            var cantidad = movimiento.Sum(q => q.CantidadAislada);
            var inventario = await dbContext.LotesEnSucursal
                .FirstOrDefaultAsync(i => i.SucursalId == sucursalId && i.LoteId == loteId, cancellationToken);

            if (inventario is null)
            {
                return Result.Failure(await StockSucursalErrors.SinRegistroAsync(dbContext, loteId, cancellationToken));
            }

            if (!liberado && inventario.CantidadFisica < cantidad)
            {
                return Result.Failure(Error.Conflict("DigemidInventarioCuarentena.StockInsuficiente", "The branch does not have enough stock of the batch."));
            }

            inventario.AddStock(liberado ? cantidad : -cantidad);
        }

        return Result.Success();
    }

    private async Task<Result> AddActaAsync(ActaDestruccionDatos datos, List<DigemidInventarioCuarentena> registros, CancellationToken cancellationToken)
    {
        if (!await dbContext.Empleados.AnyAsync(e => e.Id == datos.RegenteResponsableId, cancellationToken))
        {
            return Result.Failure(Error.NotFound("Empleado.NotFound", "The specified employee does not exist."), 404);
        }

        if (await dbContext.DIGEMIDActasDestruccion.AnyAsync(a => a.NumeroResolucionInterna == datos.NumeroResolucionInterna && !a.IsDeleted, cancellationToken))
        {
            return Result.Failure(Error.Conflict("DigemidActaDestruccion.Numero.Duplicado", "The record number is already used."), 409);
        }

        var actaResult = DigemidActaDestruccion.Create(
            datos.NumeroResolucionInterna, datos.EmpresaResiduosBiocontaminados, datos.ManifiestoTransporteDoc,
            datos.FechaEjecucion, datos.RegenteResponsableId, null);
        if (actaResult.IsFailure)
        {
            return Result.Failure(actaResult.Error);
        }

        _ = dbContext.DIGEMIDActasDestruccion.Add(actaResult.Value!);

        foreach (var registro in registros)
        {
            var detalleResult = DigemidActaDetalle.Create(actaResult.Value!.Id, registro.Id, registro.CantidadAislada);
            if (detalleResult.IsFailure)
            {
                return Result.Failure(detalleResult.Error);
            }

            _ = dbContext.DIGEMIDActasDetalle.Add(detalleResult.Value!);
        }

        return Result.Success();
    }
}
