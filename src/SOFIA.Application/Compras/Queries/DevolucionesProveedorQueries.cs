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

public record DevolucionProveedorLineaDto(string ProductoNombre, string NumeroLote, decimal CantidadBase);

public record DevolucionProveedorDto(
    Guid Id, DateTimeOffset Fecha, string Motivo, string? Notas, decimal Monto, decimal SaldoFavor, List<DevolucionProveedorLineaDto> Lineas);

public record DevolucionesDeOrdenDto(List<DevolvibleDto> Devolvibles, List<DevolucionProveedorDto> Devoluciones);

public record GetDevolucionesDeOrdenQuery(Guid OrdenId) : IRequest<Result<DevolucionesDeOrdenDto>>;

public record GetDevolucionProveedorPdfQuery(Guid Id) : IRequest<Result<ArchivoPdfDto>>;

public class GetDevolucionesDeOrdenHandler(IApplicationDbContext context, ISucursalAccess sucursalAccess)
    : IRequestHandler<GetDevolucionesDeOrdenQuery, Result<DevolucionesDeOrdenDto>>
{
    public async Task<Result<DevolucionesDeOrdenDto>> Handle(GetDevolucionesDeOrdenQuery request, CancellationToken cancellationToken)
    {
        var cargada = await CompraAccess.CargarAsync(
            context.OrdenesCompra.AsNoTracking().Include(o => o.Detalles).Include(o => o.Recepciones).ThenInclude(r => r.Detalles),
            sucursalAccess, request.OrdenId, cancellationToken);
        if (cargada.IsFailure)
        {
            return Result.Failure<DevolucionesDeOrdenDto>(cargada.Error, cargada.StatusCode);
        }

        var devoluciones = await context.DevolucionesProveedor.AsNoTracking()
            .Include(d => d.Detalles)
            .Where(d => d.OrdenId == request.OrdenId)
            .OrderBy(d => d.Fecha)
            .ToListAsync(cancellationToken);

        return Result.Success(new DevolucionesDeOrdenDto(
            await Devolvibles.CalcularAsync(context, cargada.Value!, cancellationToken),
            [.. devoluciones.Select(d => new DevolucionProveedorDto(
                d.Id, d.Fecha, d.Motivo.ToString(), d.Notas, d.Monto, d.SaldoFavor,
                [.. d.Detalles.Select(l => new DevolucionProveedorLineaDto(l.ProductoNombre, l.NumeroLote, l.CantidadBase))]))]));
    }
}

public class GetDevolucionProveedorPdfHandler(
    IApplicationDbContext context, ISucursalAccess sucursalAccess, ICurrentUser currentUser, IOrdenCompraPdfGenerator generator)
    : IRequestHandler<GetDevolucionProveedorPdfQuery, Result<ArchivoPdfDto>>
{
    private static readonly Dictionary<MotivoDevolucionProveedor, string> Motivos = new()
    {
        [MotivoDevolucionProveedor.Danado] = "Producto dañado",
        [MotivoDevolucionProveedor.PorVencer] = "Por vencer",
        [MotivoDevolucionProveedor.Vencido] = "Vencido",
        [MotivoDevolucionProveedor.ErrorEnvio] = "Error de envío",
        [MotivoDevolucionProveedor.Otro] = "Otro"
    };

    public async Task<Result<ArchivoPdfDto>> Handle(GetDevolucionProveedorPdfQuery request, CancellationToken cancellationToken)
    {
        var devolucion = await context.DevolucionesProveedor.AsNoTracking().Include(d => d.Detalles)
            .FirstOrDefaultAsync(d => d.Id == request.Id, cancellationToken);
        var empresaId = currentUser.GetEmpresaId();
        if (devolucion is null || empresaId.IsFailure || !await sucursalAccess.CanAccessAsync(devolucion.SucursalId, cancellationToken))
        {
            return Result.Failure<ArchivoPdfDto>(Error.NotFound("DevolucionProveedor.NotFound", "The return does not exist."), 404);
        }

        var empresa = await context.Empresas.AsNoTracking().FirstOrDefaultAsync(e => e.Id == empresaId.Value, cancellationToken);
        var sucursal = await context.Sucursales.AsNoTracking().IgnoreQueryFilters([QueryFilters.SoftDelete])
            .FirstOrDefaultAsync(s => s.Id == devolucion.SucursalId, cancellationToken);
        var proveedor = await context.Proveedores.AsNoTracking().IgnoreQueryFilters([QueryFilters.SoftDelete])
            .FirstOrDefaultAsync(p => p.Id == devolucion.ProveedorId, cancellationToken);
        var numero = OrdenCompra.FormatearNumero(await context.OrdenesCompra.Where(o => o.Id == devolucion.OrdenId)
            .Select(o => o.Numero).FirstOrDefaultAsync(cancellationToken));

        var notas = $"Motivo: {Motivos[devolucion.Motivo]}. {devolucion.Notas}".Trim();
        var documento = new OrdenCompraPdf(
            numero, devolucion.Fecha, null, empresa?.Nombre ?? string.Empty, empresa?.RUC?.Value,
            sucursal?.Nombre ?? string.Empty, sucursal?.Direccion_Fisica ?? string.Empty,
            proveedor?.RazonSocial ?? string.Empty, proveedor?.TaxId ?? string.Empty, notas,
            [.. devolucion.Detalles.Select(l => new OrdenCompraPdfLinea(l.ProductoNombre, $"Lote {l.NumeroLote}", l.CantidadBase))],
            EsDevolucion: true);

        return Result.Success(new ArchivoPdfDto($"devolucion-{numero}.pdf", generator.Generar(documento)));
    }
}
