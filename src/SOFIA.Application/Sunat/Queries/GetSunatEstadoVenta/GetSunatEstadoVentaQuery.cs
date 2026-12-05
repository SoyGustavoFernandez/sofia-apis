using MediatR;
using SOFIA.Application.Sunat.Common;
using SOFIA.Domain.Common;

namespace SOFIA.Application.Sunat.Queries.GetSunatEstadoVenta;

public record GetSunatEstadoVentaQuery(Guid VentaId) : IRequest<Result<SunatEstadoVentaDto>>;
