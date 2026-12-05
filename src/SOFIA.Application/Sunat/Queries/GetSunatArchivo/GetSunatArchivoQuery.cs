using MediatR;
using SOFIA.Application.Sunat.Contracts;
using SOFIA.Domain.Common;

namespace SOFIA.Application.Sunat.Queries.GetSunatArchivo;

// Formato only applies to the PDF, null takes the print format of the sale's branch
public record GetSunatArchivoQuery(Guid ComprobanteId, TipoArchivoSunat Tipo, string? Formato = null) : IRequest<Result<SunatFile>>;
