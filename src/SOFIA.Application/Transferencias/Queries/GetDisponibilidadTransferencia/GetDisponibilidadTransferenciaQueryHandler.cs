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

        var ahora = DateTimeOffset.UtcNow;
        var vendible = context.LotesEnSucursal.WhereVendibleEnSucursal(context.DigemidInventarioCuarentena, request.SucursalId, ahora);
        var reservas = ReservasInventario.Activas(context, request.SucursalId, ahora)
            .Select(linea => new { linea.ProductoId, Cantidad = linea.CantidadAceptada * linea.UnidadesPorPresentacion });

        var retornos = ReservasInventario.Retornos(context, request.SucursalId, ahora);
        var saldo = await context.PresentacionesVenta.Where(presentacion => presentacion.Id == request.PresentacionId)
            .Select(presentacion => new
            {
                presentacion.CantidadUnidadesBase,
                Fisico = vendible.Where(stock => stock.Lote!.ProductoId == presentacion.ProductoId).Sum(stock => (decimal?)stock.CantidadFisica) ?? 0,
                Reservado = (reservas.Where(reserva => reserva.ProductoId == presentacion.ProductoId).Sum(reserva => (decimal?)reserva.Cantidad) ?? 0) + (retornos.Where(detalle => detalle.Lote!.ProductoId == presentacion.ProductoId).Sum(detalle => (decimal?)detalle.CantidadEnviada) ?? 0)
            }).SingleOrDefaultAsync(cancellationToken);

        return saldo is null
            ? Result.Failure<DisponibilidadTransferenciaDto>(Error.NotFound("Transferencia.PresentacionNotFound", "Presentation not found."), 404)
            : Result.Success(new DisponibilidadTransferenciaDto(Math.Max(0, saldo.Fisico - saldo.Reservado), saldo.CantidadUnidadesBase));
    }
}
