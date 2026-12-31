using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Extensions;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;

namespace SOFIA.Application.Onboarding.Commands.RegistrarProductoSinStock;

public class RegistrarProductoSinStockCommandHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IRequestHandler<RegistrarProductoSinStockCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(RegistrarProductoSinStockCommand request, CancellationToken cancellationToken)
    {
        var sucursalResult = currentUser.GetSucursalId();
        if (sucursalResult.IsFailure)
        {
            return Result.Failure<Guid>(sucursalResult.Error);
        }

        var codigo = request.CodigoNacional.Trim();
        var existente = await context.Medicamentos.FirstOrDefaultAsync(m => m.CodigoNacional == codigo && !m.IsDeleted, cancellationToken);
        var productoResult = existente is null
            ? await CrearProductoAsync(request, codigo, cancellationToken)
            : await ValidarExistenteAsync(existente, cancellationToken);
        if (productoResult.IsFailure)
        {
            return Result.Failure<Guid>(productoResult.Error);
        }

        var stockResult = await AsegurarLoteAsync(productoResult.Value!.Id, sucursalResult.Value, cancellationToken);
        if (stockResult.IsFailure)
        {
            return Result.Failure<Guid>(stockResult.Error);
        }

        _ = await context.SaveChangesAsync(cancellationToken);

        return Result.Success(productoResult.Value!.Id, 201);
    }

    // The product is already in the company catalog, so only its sale data stays as it is
    private async Task<Result<Medicamento>> ValidarExistenteAsync(Medicamento producto, CancellationToken cancellationToken)
    {
        if (producto.CondicionVenta is not (CondicionVenta.VentaLibreOTC or CondicionVenta.RecetaSimple))
        {
            return Result.Failure<Medicamento>(Error.Validation("Venta.Lote.ControladoRequiereLote", "Retained-prescription and narcotic products need a registered lot."));
        }

        if (producto.PrecioVentaBase is null or <= 0)
        {
            return Result.Failure<Medicamento>(Error.Validation("Venta.SinPrecio", "The product has no sale price configured."));
        }

        return await context.LotesInventario.AnyAsync(l => l.ProductoId == producto.Id && !l.SinControlStock && !l.IsDeleted, cancellationToken)
            ? Result.Failure<Medicamento>(Error.Validation("Venta.Lote.YaControlaStock", "This product already tracks stock; sell one of its lots."))
            : Result.Success(producto);
    }

    private async Task<Result<Medicamento>> CrearProductoAsync(RegistrarProductoSinStockCommand request, string codigo, CancellationToken cancellationToken)
    {
        // Tenant-filtered lookup: a unit of another company must not be stored as a reference
        if (!await context.UnidadesMedida.AnyAsync(u => u.Id == request.UnidadBaseId, cancellationToken))
        {
            return Result.Failure<Medicamento>(Error.NotFound("UnidadMedida.NotFound", "The specified unit of measure does not exist."), 404);
        }

        var nombreLaboratorio = request.LaboratorioNombre.Trim();
        var laboratorio = await context.Laboratorios.FirstOrDefaultAsync(l => l.NombreCompania == nombreLaboratorio, cancellationToken);
        if (laboratorio is null)
        {
            var laboratorioResult = Laboratorio.Create(nombreLaboratorio, null);
            if (laboratorioResult.IsFailure)
            {
                return Result.Failure<Medicamento>(laboratorioResult.Error);
            }

            laboratorio = laboratorioResult.Value!;
            _ = context.Laboratorios.Add(laboratorio);
        }

        var productoResult = Medicamento.Create(
            codigo, request.NombreComercial.Trim(), laboratorio.Id, request.UnidadBaseId, request.CondicionVenta, request.PrecioVentaBase);
        if (productoResult.IsSuccess)
        {
            _ = context.Medicamentos.Add(productoResult.Value!);
        }

        return productoResult;
    }

    // Safe to repeat: each branch gets its own stock row the first time it sells the product
    private async Task<Result> AsegurarLoteAsync(Guid productoId, Guid sucursalId, CancellationToken cancellationToken)
    {
        var lote = await context.LotesInventario.FirstOrDefaultAsync(l => l.ProductoId == productoId && l.SinControlStock && !l.IsDeleted, cancellationToken);
        if (lote is null)
        {
            lote = LoteInventario.CrearSinControl(productoId);
            _ = context.LotesInventario.Add(lote);
        }
        else if (await context.LotesEnSucursal.AnyAsync(i => i.LoteId == lote.Id && i.SucursalId == sucursalId, cancellationToken))
        {
            return Result.Success();
        }

        var stockResult = InventarioSucursal.Create(sucursalId, lote.Id, LoteInventario.CantidadSinControl);
        if (stockResult.IsFailure)
        {
            return Result.Failure(stockResult.Error);
        }

        _ = context.LotesEnSucursal.Add(stockResult.Value!);
        return Result.Success();
    }
}
