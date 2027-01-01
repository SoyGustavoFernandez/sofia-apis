using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Extensions;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Domain.Common;
using SOFIA.Domain.Enums;
using SOFIA.Application.Common.Behaviors;

namespace SOFIA.Application.Ventas.Queries.ReporteDescuentos;

public record DescuentoCajeroDto(Guid EmpleadoId, string Empleado, int Ventas, decimal Descuento);

public record ReporteDescuentosDto(decimal Maximo, decimal Total, List<DescuentoCajeroDto> Cajeros);

// Dates are local calendar days, both included
public record GetReporteDescuentosQuery(DateOnly Desde, DateOnly Hasta) : IRequest<Result<ReporteDescuentosDto>>;

public record GuardarDescuentoMaximoCommand(decimal Maximo) : ICommand;

public class GetReporteDescuentosHandler(IApplicationDbContext context, ICurrentUser currentUser, ISucursalAccess sucursalAccess)
    : IRequestHandler<GetReporteDescuentosQuery, Result<ReporteDescuentosDto>>
{
    public async Task<Result<ReporteDescuentosDto>> Handle(GetReporteDescuentosQuery request, CancellationToken cancellationToken)
    {
        var empresa = currentUser.GetEmpresaId();
        if (empresa.IsFailure)
        {
            return Result.Failure<ReporteDescuentosDto>(empresa.Error, 403);
        }

        // Peru is UTC-5 all year
        var desde = request.Desde.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc).AddHours(5);
        var hasta = request.Hasta.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc).AddHours(5);
        var permitidas = await sucursalAccess.GetAllowedSucursalesAsync(cancellationToken);

        var lineas = context.DetallesVenta.AsNoTracking()
            .Where(d => d.PrecioLista != null && d.Venta!.Estado == EstadoVenta.Completada && d.Venta.FechaHoraUtc >= desde && d.Venta.FechaHoraUtc < hasta);
        if (permitidas is not null)
        {
            lineas = lineas.Where(d => permitidas.Contains(d.Venta!.SucursalId));
        }

        var filas = await lineas
            .Select(d => new { d.Venta!.EmpleadoId, d.VentaId, Descuento = (d.PrecioLista!.Value - d.PrecioFijadoUnidad) * d.CantidadVendida })
            .ToListAsync(cancellationToken);

        var ids = filas.Select(f => f.EmpleadoId).Distinct().ToList();
        var nombres = await context.Empleados.AsNoTracking().Where(e => ids.Contains(e.Id))
            .ToDictionaryAsync(e => e.Id, e => $"{e.Nombres} {e.Apellido_Paterno}", cancellationToken);
        var maximo = await context.Empresas.Where(e => e.Id == empresa.Value).Select(e => e.DescuentoMaximoPorcentaje).FirstOrDefaultAsync(cancellationToken);

        return Result.Success(new ReporteDescuentosDto(
            maximo,
            Math.Round(filas.Sum(f => f.Descuento), 2),
            [.. filas.GroupBy(f => f.EmpleadoId)
                .Select(g => new DescuentoCajeroDto(g.Key, nombres.GetValueOrDefault(g.Key, "-"), g.Select(f => f.VentaId).Distinct().Count(), Math.Round(g.Sum(f => f.Descuento), 2)))
                .OrderByDescending(c => c.Descuento)]));
    }
}

public class GuardarDescuentoMaximoHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IRequestHandler<GuardarDescuentoMaximoCommand, Result>
{
    public async Task<Result> Handle(GuardarDescuentoMaximoCommand request, CancellationToken cancellationToken)
    {
        var empresaId = currentUser.GetEmpresaId();
        var empresa = empresaId.IsSuccess
            ? await context.Empresas.AsTracking().FirstOrDefaultAsync(e => e.Id == empresaId.Value, cancellationToken)
            : null;
        if (empresa is null)
        {
            return Result.Failure(Error.NotFound("Empresa.NotFound", "The company does not exist."), 404);
        }

        var result = empresa.EstablecerDescuentoMaximo(request.Maximo);
        if (result.IsFailure)
        {
            return result;
        }

        _ = await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
