using MediatR;
using SOFIA.Domain.Common;

namespace SOFIA.Application.Transferencias.Queries.GetOpcionesTransferencia;

public sealed record GetOpcionesTransferenciaQuery(string Tipo, string? Texto, Guid? ProductoId) : IRequest<Result<List<OpcionTransferenciaDto>>>;
public sealed record OpcionTransferenciaDto(Guid Id, string Nombre, decimal? Cantidad = null, Guid? ProductoId = null);
