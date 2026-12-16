using MediatR;
using SOFIA.Application.Common.Models;
using SOFIA.Domain.Common;

namespace SOFIA.Application.DIGEMID.Queries.GetCuarentena;

public record GetCuarentenaQuery(
    Guid? SucursalId,
    string? EstadoResolucion,
    DateTime? FechaInicio,
    DateTime? FechaFin,
    int PageNumber = 1,
    int PageSize = 10,
    string? ProductoNombre = null,
    string? NumeroLote = null,
    bool? EsDevolucion = null) : IRequest<Result<PaginatedList<CuarentenaResumenDto>>>;
