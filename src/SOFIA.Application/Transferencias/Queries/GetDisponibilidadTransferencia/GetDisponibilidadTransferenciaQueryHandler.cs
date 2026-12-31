using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Extensions;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Inventarios.Common;
using SOFIA.Domain.Common;

namespace SOFIA.Application.Transferencias.Queries.GetDisponibilidadTransferencia;

public sealed class GetDisponibilidadTransferenciaQueryHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IRequestHandler<GetDisponibilidadTransferenciaQuery, Result<DisponibilidadTransferenciaDto>>
{
    public async Task<Result<DisponibilidadTransferenciaDto>> Handle(GetDisponibilidadTransferenciaQuery request, CancellationToken cancellationToken)
    {
        var sucursalUsuario = currentUser.GetSucursalId();
        if (sucursalUsuario.IsFailure)
        {
            return Result.Failure<DisponibilidadTransferenciaDto>(sucursalUsuario.Error);
        }

        if (!await context.Sucursales.AnyAsync(sucursal => sucursal.Id == request.SucursalId, cancellationToken))
        {
            return Result.Failure<DisponibilidadTransferenciaDto>(Error.NotFound("Transferencia.SucursalDestinoNotFound", "Branch not found."), 404);
        }

        var factor = request.PresentacionId is null
            ? await context.Medicamentos.Where(medicamento => medicamento.Id == request.ProductoId).Select(_ => (decimal?)1m).SingleOrDefaultAsync(cancellationToken)
            : await context.PresentacionesVenta.Where(presentacion => presentacion.Id == request.PresentacionId && presentacion.ProductoId == request.ProductoId)
                .Select(presentacion => (decimal?)presentacion.CantidadUnidadesBase).SingleOrDefaultAsync(cancellationToken);
        if (factor is null)
        {
            return Result.Failure<DisponibilidadTransferenciaDto>(Error.NotFound("Transferencia.PresentacionNotFound", "Product or presentation not found."), 404);
        }

        var ahora = DateTimeOffset.UtcNow;
        var fisico = await context.LotesEnSucursal.WhereVendibleEnSucursal(context.DigemidInventarioCuarentena, request.SucursalId, ahora)
            .Where(stock => !stock.Lote!.SinControlStock && stock.Lote.ProductoId == request.ProductoId).SumAsync(stock => (decimal?)stock.CantidadFisica, cancellationToken) ?? 0;
        var reservado = await ReservasInventario.Activas(context, request.SucursalId, ahora).Where(linea => linea.ProductoId == request.ProductoId)
            .SumAsync(linea => (decimal?)(linea.CantidadAceptada * linea.UnidadesPorPresentacion), cancellationToken) ?? 0;
        reservado += await ReservasInventario.Retornos(context, request.SucursalId, ahora).Where(detalle => detalle.Lote!.ProductoId == request.ProductoId)
            .SumAsync(detalle => (decimal?)detalle.CantidadEnviada, cancellationToken) ?? 0;

        return Result.Success(new DisponibilidadTransferenciaDto(Math.Max(0, fisico - reservado), factor.Value));
    }
}
