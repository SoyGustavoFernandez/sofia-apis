using MediatR;
using SOFIA.Domain.Common;

namespace SOFIA.Application.Transferencias.Queries.GetDisponibilidadTransferencia;

public sealed record GetDisponibilidadTransferenciaQuery(Guid SucursalId, Guid ProductoId, Guid? PresentacionId = null) : IRequest<Result<DisponibilidadTransferenciaDto>>;

public sealed record DisponibilidadTransferenciaDto(decimal DisponibleBase, decimal UnidadesPorPresentacion);
