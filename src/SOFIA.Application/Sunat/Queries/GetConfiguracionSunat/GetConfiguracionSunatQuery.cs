using MediatR;
using SOFIA.Domain.Common;

namespace SOFIA.Application.Sunat.Queries.GetConfiguracionSunat;

public record GetConfiguracionSunatQuery(Guid EmpresaId) : IRequest<Result<ConfiguracionSunatDto>>;
