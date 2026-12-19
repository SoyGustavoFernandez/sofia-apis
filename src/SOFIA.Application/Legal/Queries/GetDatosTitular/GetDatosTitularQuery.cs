using MediatR;
using SOFIA.Domain.Common;

namespace SOFIA.Application.Legal.Queries.GetDatosTitular;

public record GetDatosTitularQuery : IRequest<Result<DatosTitularDto>>;
