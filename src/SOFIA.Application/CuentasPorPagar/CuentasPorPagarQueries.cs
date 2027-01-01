using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Extensions;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Application.POS.Common;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.CuentasPorPagar;

public record CuentaPorPagarDto(
    Guid Id, Guid ProveedorId, string ProveedorNombre, string OrdenNumero, string? Documento,
    decimal Monto, decimal MontoPagado, decimal MontoAcreditado, decimal Saldo,
    DateOnly FechaEmision, DateOnly FechaVencimiento, string Estado);

public record PagoDto(Guid Id, decimal Monto, DateOnly Fecha, string Metodo, string? Referencia, bool Anulado, bool DeCaja = false);

public record CuentaPorPagarDetalleDto(CuentaPorPagarDto Cuenta, List<PagoDto> Pagos, decimal? EfectivoCaja = null);

public record SaldoProveedorDto(Guid ProveedorId, string ProveedorNombre, decimal Saldo, decimal Vencido);

public record ResumenPorPagarDto(decimal Saldo, decimal Vencido, List<SaldoProveedorDto> Proveedores, decimal SaldoFavor = 0);

// Filtro: pendientes, vencidas, por-vencer (next 7 days) or pagadas
public record GetCuentasPorPagarQuery : IRequest<Result<PaginatedList<CuentaPorPagarDto>>>
{
    public string? Filtro { get; init; }
    public Guid? ProveedorId { get; init; }
    public int PageNumber { get; init; } = 1;
    public int PageSize { get; init; } = 10;
}

public record GetCuentaPorPagarByIdQuery(Guid Id) : IRequest<Result<CuentaPorPagarDetalleDto>>;

public record GetResumenPorPagarQuery : IRequest<Result<ResumenPorPagarDto>>;

public static class FechaLocal
{
    // Peru has no daylight saving, so its calendar day is always UTC-5
    public static DateOnly Hoy() => DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-5)).DateTime);
}

internal static class CuentasPorPagarLectura
{
    public const int DiasPorVencer = 7;

    public static async Task<IQueryable<CuentaPorPagar>> VisiblesAsync(
        IApplicationDbContext context, ISucursalAccess sucursalAccess, CancellationToken cancellationToken)
    {
        var permitidas = await sucursalAccess.GetAllowedSucursalesAsync(cancellationToken);
        var query = context.CuentasPorPagar.AsNoTracking();
        return permitidas is null ? query : query.Where(c => permitidas.Contains(c.SucursalId));
    }

    public static async Task<List<CuentaPorPagarDto>> ADtoAsync(
        IApplicationDbContext context, IReadOnlyCollection<CuentaPorPagar> cuentas, CancellationToken cancellationToken)
    {
        var proveedorIds = cuentas.Select(c => c.ProveedorId).Distinct().ToList();
        var ordenIds = cuentas.Select(c => c.OrdenId).Distinct().ToList();
        var proveedores = await context.Proveedores.IgnoreQueryFilters([QueryFilters.SoftDelete])
            .Where(p => proveedorIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.RazonSocial, cancellationToken);
        var ordenes = await context.OrdenesCompra.Where(o => ordenIds.Contains(o.Id)).ToDictionaryAsync(o => o.Id, o => o.Numero, cancellationToken);
        var hoy = FechaLocal.Hoy();

        return [.. cuentas.Select(c => new CuentaPorPagarDto(
            c.Id, c.ProveedorId, proveedores.GetValueOrDefault(c.ProveedorId, string.Empty),
            OrdenCompra.FormatearNumero(ordenes.GetValueOrDefault(c.OrdenId)), c.Documento,
            c.Monto, c.MontoPagado, c.MontoAcreditado, c.Saldo, c.FechaEmision, c.FechaVencimiento,
            c.Saldo <= 0 ? "Pagada" : c.FechaVencimiento < hoy ? "Vencida" : "Pendiente"))];
    }
}

public class GetCuentasPorPagarHandler(IApplicationDbContext context, ISucursalAccess sucursalAccess)
    : IRequestHandler<GetCuentasPorPagarQuery, Result<PaginatedList<CuentaPorPagarDto>>>
{
    public async Task<Result<PaginatedList<CuentaPorPagarDto>>> Handle(GetCuentasPorPagarQuery request, CancellationToken cancellationToken)
    {
        var query = await CuentasPorPagarLectura.VisiblesAsync(context, sucursalAccess, cancellationToken);
        var hoy = FechaLocal.Hoy();
        var limite = hoy.AddDays(CuentasPorPagarLectura.DiasPorVencer);

        query = request.Filtro switch
        {
            "pendientes" => query.Where(c => c.Monto > c.MontoPagado + c.MontoAcreditado),
            "vencidas" => query.Where(c => c.Monto > c.MontoPagado + c.MontoAcreditado && c.FechaVencimiento < hoy),
            "por-vencer" => query.Where(c => c.Monto > c.MontoPagado + c.MontoAcreditado && c.FechaVencimiento >= hoy && c.FechaVencimiento <= limite),
            "pagadas" => query.Where(c => c.Monto <= c.MontoPagado + c.MontoAcreditado),
            _ => query
        };

        if (request.ProveedorId.HasValue)
        {
            query = query.Where(c => c.ProveedorId == request.ProveedorId);
        }

        var pagina = await PaginatedList<CuentaPorPagar>.CreateAsync(
            query.OrderBy(c => c.FechaVencimiento).ThenBy(c => c.CreatedAt), request.PageNumber, request.PageSize);
        var items = await CuentasPorPagarLectura.ADtoAsync(context, pagina.Items, cancellationToken);

        return Result.Success(new PaginatedList<CuentaPorPagarDto>(items, pagina.TotalCount, pagina.PageNumber, request.PageSize));
    }
}

public class GetCuentaPorPagarByIdHandler(IApplicationDbContext context, ISucursalAccess sucursalAccess, ICurrentUser currentUser)
    : IRequestHandler<GetCuentaPorPagarByIdQuery, Result<CuentaPorPagarDetalleDto>>
{
    public async Task<Result<CuentaPorPagarDetalleDto>> Handle(GetCuentaPorPagarByIdQuery request, CancellationToken cancellationToken)
    {
        var query = await CuentasPorPagarLectura.VisiblesAsync(context, sucursalAccess, cancellationToken);
        var cuenta = await query.Include(c => c.Pagos).FirstOrDefaultAsync(c => c.Id == request.Id, cancellationToken);
        if (cuenta is null)
        {
            return Result.Failure<CuentaPorPagarDetalleDto>(Error.NotFound("CuentaPorPagar.NotFound", "The payable does not exist."), 404);
        }

        var dto = (await CuentasPorPagarLectura.ADtoAsync(context, [cuenta], cancellationToken))[0];
        var empleado = currentUser.GetEmpleadoId();
        var caja = empleado.IsSuccess
            ? await CuentaPorPagarCarga.CajaAbiertaAsync(context, empleado.Value, cuenta.SucursalId, cancellationToken)
            : null;
        decimal? efectivo = caja is null ? null : await ArqueoCajaCalculator.CalcularEfectivoEsperadoAsync(context, caja, cancellationToken);
        return Result.Success(new CuentaPorPagarDetalleDto(dto,
            [.. cuenta.Pagos.OrderByDescending(p => p.Fecha).ThenByDescending(p => p.CreatedAt)
                .Select(p => new PagoDto(p.Id, p.Monto, p.Fecha, p.Metodo.ToString(), p.Referencia, p.AnuladoEn is not null, p.SesionId is not null))],
            efectivo));
    }
}

public class GetResumenPorPagarHandler(IApplicationDbContext context, ISucursalAccess sucursalAccess)
    : IRequestHandler<GetResumenPorPagarQuery, Result<ResumenPorPagarDto>>
{
    public async Task<Result<ResumenPorPagarDto>> Handle(GetResumenPorPagarQuery request, CancellationToken cancellationToken)
    {
        var query = await CuentasPorPagarLectura.VisiblesAsync(context, sucursalAccess, cancellationToken);
        var hoy = FechaLocal.Hoy();

        var saldos = await query
            .Where(c => c.Monto > c.MontoPagado + c.MontoAcreditado)
            .GroupBy(c => c.ProveedorId)
            .Select(g => new
            {
                ProveedorId = g.Key,
                Saldo = g.Sum(c => c.Monto - c.MontoPagado - c.MontoAcreditado),
                Vencido = g.Sum(c => c.FechaVencimiento < hoy ? c.Monto - c.MontoPagado - c.MontoAcreditado : 0)
            })
            .ToListAsync(cancellationToken);

        var ids = saldos.Select(s => s.ProveedorId).ToList();
        var nombres = await context.Proveedores.IgnoreQueryFilters([QueryFilters.SoftDelete])
            .Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.RazonSocial, cancellationToken);

        return Result.Success(new ResumenPorPagarDto(
            saldos.Sum(s => s.Saldo),
            saldos.Sum(s => s.Vencido),
            [.. saldos.OrderByDescending(s => s.Saldo)
                .Select(s => new SaldoProveedorDto(s.ProveedorId, nombres.GetValueOrDefault(s.ProveedorId, string.Empty), s.Saldo, s.Vencido))],
            await context.DevolucionesProveedor.SumAsync(d => d.SaldoFavor, cancellationToken)));
    }
}
