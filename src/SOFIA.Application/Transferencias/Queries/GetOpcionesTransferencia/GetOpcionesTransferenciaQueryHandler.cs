using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Extensions;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Inventarios.Common;
using SOFIA.Domain.Common;

namespace SOFIA.Application.Transferencias.Queries.GetOpcionesTransferencia;

public sealed class GetOpcionesTransferenciaQueryHandler(IApplicationDbContext context, ICurrentUser currentUser) : IRequestHandler<GetOpcionesTransferenciaQuery, Result<List<OpcionTransferenciaDto>>>
{
    public async Task<Result<List<OpcionTransferenciaDto>>> Handle(GetOpcionesTransferenciaQuery request, CancellationToken cancellationToken)
    {
        var sede = currentUser.GetSucursalId();
        if (sede.IsFailure)
        {
            return Result.Failure<List<OpcionTransferenciaDto>>(sede.Error);
        }

        var texto = request.Texto?.Trim() ?? string.Empty;
        if (request.Tipo == "presentaciones")
        {
            return Result.Success(await BuscarProductosAsync(texto, cancellationToken));
        }

        var opciones = request.Tipo switch
        {
            "sucursales" => context.Sucursales.Where(s => s.Id != sede.Value && s.Nombre.Contains(texto)).OrderBy(s => s.Nombre).Select(s => new OpcionTransferenciaDto(s.Id, s.Nombre, null)),
            "lotes" when request.ProductoId.HasValue => context.LotesEnSucursal.WhereVendibleEnSucursal(context.DigemidInventarioCuarentena, sede.Value, DateTimeOffset.UtcNow)
                .Where(stock => !stock.Lote!.SinControlStock && stock.Lote.ProductoId == request.ProductoId && stock.Lote.NumeroLoteMfr.Contains(texto)).OrderBy(stock => stock.Lote!.FechaCaducidad)
                .Select(stock => new OpcionTransferenciaDto(stock.LoteId, stock.Lote!.NumeroLoteMfr, stock.CantidadFisica)),
            _ => null
        };
        return opciones is null ? Result.Failure<List<OpcionTransferenciaDto>>(Error.Validation("Transferencia.Filtro", "Invalid lookup."))
            : Result.Success(await opciones.Take(100).ToListAsync(cancellationToken));
    }

    // Each presentation plus the base unit, unless a presentation of one unit already covers it
    private async Task<List<OpcionTransferenciaDto>> BuscarProductosAsync(string texto, CancellationToken cancellationToken)
    {
        var presentaciones = await context.PresentacionesVenta.Where(p => p.Producto!.NombreComercial.Contains(texto))
            .OrderBy(p => p.Producto!.NombreComercial).ThenBy(p => p.Descripcion).Take(100)
            .Select(p => new OpcionTransferenciaDto(p.Id, p.Producto!.NombreComercial + " - " + p.Descripcion, p.CantidadUnidadesBase, p.ProductoId))
            .ToListAsync(cancellationToken);
        var unidades = await (from medicamento in context.Medicamentos
                              join unidad in context.UnidadesMedida on medicamento.UnidadBaseId equals unidad.Id
                              where medicamento.NombreComercial.Contains(texto)
                                  && !context.PresentacionesVenta.Any(p => p.ProductoId == medicamento.Id && p.CantidadUnidadesBase == 1)
                              orderby medicamento.NombreComercial
                              select new OpcionTransferenciaDto(medicamento.Id, medicamento.NombreComercial + " - " + unidad.Descripcion, 1m, medicamento.Id))
            .Take(100).ToListAsync(cancellationToken);

        return [.. presentaciones.Concat(unidades).OrderBy(opcion => opcion.Nombre).Take(100)];
    }
}
