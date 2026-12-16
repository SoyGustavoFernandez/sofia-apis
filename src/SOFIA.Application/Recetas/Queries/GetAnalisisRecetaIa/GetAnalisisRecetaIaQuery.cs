using MediatR;
using SOFIA.Domain.Common;

namespace SOFIA.Application.Recetas.Queries.GetAnalisisRecetaIa;

public record GetAnalisisRecetaIaQuery : IRequest<Result<AnalisisRecetaIaDto>>;
