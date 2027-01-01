using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Extensions;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Application.Compras.Common;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;

namespace SOFIA.Application.Compras.Queries;

public record ArchivoPdfDto(string Nombre, byte[] Contenido);

public record GetOrdenCompraPdfQuery(Guid Id) : IRequest<Result<ArchivoPdfDto>>;

public class GetOrdenCompraPdfHandler(
    IApplicationDbContext context, ISucursalAccess sucursalAccess, ICurrentUser currentUser, IOrdenCompraPdfGenerator generator)
    : IRequestHandler<GetOrdenCompraPdfQuery, Result<ArchivoPdfDto>>
{
    public async Task<Result<ArchivoPdfDto>> Handle(GetOrdenCompraPdfQuery request, CancellationToken cancellationToken)
    {
        var cargada = await CompraAccess.CargarAsync(
            context.OrdenesCompra.AsNoTracking().Include(o => o.Detalles), sucursalAccess, request.Id, cancellationToken);
        if (cargada.IsFailure)
        {
            return Result.Failure<ArchivoPdfDto>(cargada.Error, cargada.StatusCode);
        }

        var orden = cargada.Value!;
        if (orden.Estado == EstadoOrdenCompra.Anulada)
        {
            return Result.Failure<ArchivoPdfDto>(Error.Conflict("OrdenCompra.Estado.Invalido", "A voided order has no PDF."), 409);
        }

        var empresaId = currentUser.GetEmpresaId();
        if (empresaId.IsFailure)
        {
            return Result.Failure<ArchivoPdfDto>(empresaId.Error, 403);
        }

        var empresa = await context.Empresas.AsNoTracking().FirstOrDefaultAsync(e => e.Id == empresaId.Value, cancellationToken);
        var sucursal = await context.Sucursales.AsNoTracking().IgnoreQueryFilters([QueryFilters.SoftDelete])
            .FirstOrDefaultAsync(s => s.Id == orden.SucursalId, cancellationToken);
        var proveedor = await context.Proveedores.AsNoTracking().IgnoreQueryFilters([QueryFilters.SoftDelete])
            .FirstOrDefaultAsync(p => p.Id == orden.ProveedorId, cancellationToken);

        var numero = OrdenCompra.FormatearNumero(orden.Numero);
        var documento = new OrdenCompraPdf(
            numero,
            orden.CreatedAt,
            orden.FechaEntregaEsperada,
            empresa?.Nombre ?? string.Empty,
            empresa?.RUC?.Value,
            sucursal?.Nombre ?? string.Empty,
            sucursal?.Direccion_Fisica ?? string.Empty,
            proveedor?.RazonSocial ?? string.Empty,
            proveedor?.TaxId ?? string.Empty,
            orden.Notas,
            [.. orden.Detalles.OrderBy(d => d.ProductoNombre).Select(d => new OrdenCompraPdfLinea(d.ProductoNombre, d.UnidadDescripcion, d.Cantidad))]);

        return Result.Success(new ArchivoPdfDto($"{numero}.pdf", generator.Generar(documento)));
    }
}
