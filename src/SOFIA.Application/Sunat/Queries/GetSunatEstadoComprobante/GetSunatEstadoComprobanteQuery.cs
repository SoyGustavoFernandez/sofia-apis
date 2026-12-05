using MediatR;
using SOFIA.Application.Sunat.Common;
using SOFIA.Domain.Common;

namespace SOFIA.Application.Sunat.Queries.GetSunatEstadoComprobante;

public record GetSunatEstadoComprobanteQuery(Guid ComprobanteId) : IRequest<Result<SunatEstadoComprobanteDto>>;
