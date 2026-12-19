using MediatR;
using SOFIA.Domain.Common;

namespace SOFIA.Application.Legal.Queries.GetEstadoTerminos;

public record GetEstadoTerminosQuery : IRequest<Result<EstadoTerminosDto>>;
