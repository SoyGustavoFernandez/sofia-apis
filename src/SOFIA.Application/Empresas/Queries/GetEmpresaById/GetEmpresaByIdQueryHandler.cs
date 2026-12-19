using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Application.Empresas.Common;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Empresas.Queries.GetEmpresaById;

public class GetEmpresaByIdQueryHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IRequestHandler<GetEmpresaByIdQuery, Result<EmpresaDto>>
{
    public async Task<Result<EmpresaDto>> Handle(GetEmpresaByIdQuery request, CancellationToken cancellationToken)
    {
        var empresa = await context.EmpresasVisibles(currentUser)
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == request.Id && !e.IsDeleted, cancellationToken);

        if (empresa is null)
        {
            return Result.Failure<EmpresaDto>(Error.NotFound("Empresa.NotFound", "The company does not exist."), 404);
        }

        var consumo = await ConsumoAsync(empresa, cancellationToken);
        return Result.Success(EmpresaDto.Desde(empresa) with { CantidadSucursales = consumo.Sucursales, Consumo = consumo });
    }

    // The company was already authorised above, so the tenant filter is replaced by an explicit company condition
    private async Task<ConsumoPlan> ConsumoAsync(Empresa empresa, CancellationToken cancellationToken)
    {
        var sucursales = await context.Sucursales.IgnoreQueryFilters([QueryFilters.Tenant])
            .CountAsync(s => s.TenantId == empresa.Id && !s.IsDeleted, cancellationToken);
        var usuarios = await context.Cuentas.IgnoreQueryFilters([QueryFilters.Tenant])
            .CountAsync(c => c.TenantId == empresa.Id && c.CuentaActiva && !c.IsDeleted, cancellationToken);
        var periodo = empresa.PeriodoLecturasEn(DateTimeOffset.UtcNow);
        var lecturas = await context.LecturasIaPeriodos
            .Where(l => l.EmpresaId == empresa.Id && l.PeriodoInicio == periodo)
            .SumAsync(l => l.Cantidad, cancellationToken);

        return new ConsumoPlan(sucursales, usuarios, lecturas);
    }
}
