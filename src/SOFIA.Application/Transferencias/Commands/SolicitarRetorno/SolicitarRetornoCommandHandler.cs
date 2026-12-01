using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Extensions;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Inventarios.Common;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;

namespace SOFIA.Application.Transferencias.Commands.SolicitarRetorno;

public sealed class SolicitarRetornoCommandHandler(IApplicationDbContext context, ICurrentUser currentUser) : IRequestHandler<SolicitarRetornoCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(SolicitarRetornoCommand request, CancellationToken cancellationToken)
    {
        var sede = currentUser.GetSucursalId();
        var empleado = currentUser.GetEmpleadoId();
        if (sede.IsFailure || empleado.IsFailure)
        {
            return Result.Failure<Guid>(sede.IsFailure ? sede.Error : empleado.Error);
        }

        var original = await context.Transferencias.Include(cab => cab.Detalles).SingleOrDefaultAsync(cab => cab.Id == request.Id && cab.SucursalDestinoId == sede.Value, cancellationToken);
        if (original is null)
        {
            return Result.Failure<Guid>(Error.NotFound("Transferencia.NotFound", "Delivery not found."), 404);
        }

        var ahora = DateTimeOffset.UtcNow;
        if (await context.Transferencias.AnyAsync(cab => cab.TransferenciaOriginalId == original.Id && cab.EstadoLogistico != EstadoLogistico.Cancelada && (cab.VenceEl == null || cab.VenceEl > ahora), cancellationToken))
        {
            return Result.Failure<Guid>(Error.Validation("Transferencia.RetornoDuplicado", "A return already exists."), 409);
        }

        var retorno = original.SolicitarRetorno(sede.Value, empleado.Value, ahora);
        if (retorno.IsFailure)
        {
            return Result.Failure<Guid>(retorno.Error, retorno.StatusCode);
        }

        var valido = await VerificarStockAsync(context, retorno.Value!, ahora, cancellationToken);
        if (!valido)
        {
            return Result.Failure<Guid>(Error.Validation("Transferencia.StockInsuficiente", "Not enough eligible stock for a full return."));
        }

        _ = context.Transferencias.Add(retorno.Value!);
        _ = await context.SaveChangesAsync(cancellationToken);
        return Result.Success(retorno.Value!.Id, 201);
    }

    internal static async Task<bool> VerificarStockAsync(IApplicationDbContext context, Transferencia retorno, DateTimeOffset ahora, CancellationToken cancellationToken)
    {
        var totales = new Dictionary<Guid, decimal>();
        foreach (var detalle in retorno.Detalles)
        {
            var stock = await context.LotesEnSucursal.WhereVendibleEnSucursal(context.DigemidInventarioCuarentena, retorno.SucursalOrigenId, ahora)
                .Where(inv => inv.LoteId == detalle.LoteId).Select(inv => new { inv.CantidadFisica, inv.Lote!.ProductoId }).SingleOrDefaultAsync(cancellationToken);
            if (stock is null || stock.CantidadFisica < detalle.CantidadEnviada || !await ReservasInventario.PermiteVentaAsync(context, retorno.SucursalOrigenId, stock.ProductoId, detalle.CantidadEnviada, ahora, cancellationToken, detalle.LoteId, stock.CantidadFisica, retorno.Id))
            {
                return false;
            }

            totales[stock.ProductoId] = totales.GetValueOrDefault(stock.ProductoId) + detalle.CantidadEnviada;
        }
        foreach (var total in totales)
        {
            if (!await ReservasInventario.PermiteVentaAsync(context, retorno.SucursalOrigenId, total.Key, total.Value, ahora, cancellationToken, excluir: retorno.Id))
            {
                return false;
            }

            var fisico = await context.LotesEnSucursal.WhereVendibleEnSucursal(context.DigemidInventarioCuarentena, retorno.SucursalOrigenId, ahora)
                .Where(inv => inv.Lote!.ProductoId == total.Key).SumAsync(inv => inv.CantidadFisica, cancellationToken);
            if (fisico < total.Value)
            {
                return false;
            }
        }
        return true;
    }
}
