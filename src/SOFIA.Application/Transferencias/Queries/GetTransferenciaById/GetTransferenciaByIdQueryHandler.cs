using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Extensions;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Domain.Common;

namespace SOFIA.Application.Transferencias.Queries.GetTransferenciaById;

public class GetTransferenciaByIdQueryHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser) : IRequestHandler<GetTransferenciaByIdQuery, Result<TransferenciaDto>>
{
    public async Task<Result<TransferenciaDto>> Handle(GetTransferenciaByIdQuery request, CancellationToken cancellationToken)
    {
        var sucursalResult = currentUser.GetSucursalId();
        if (sucursalResult.IsFailure)
        {
            return Result.Failure<TransferenciaDto>(sucursalResult.Error);
        }

        var userSucursalId = sucursalResult.Value;

        var entity = await context.Transferencias
            .AsNoTracking()
            .Include(t => t.SucursalOrigen)
            .Include(t => t.SucursalDestino)
            .Include(t => t.EmpleadoEmisor)
            .Include(t => t.EmpleadoReceptor)
            .Include(t => t.Detalles)
                .ThenInclude(d => d.Lote)
            .FirstOrDefaultAsync(t => t.Id == request.Id && !t.IsDeleted, cancellationToken);

        if (entity == null)
        {
            return Result.Failure<TransferenciaDto>(Error.NotFound("Transferencia.NotFound", $"The transfer with ID {request.Id} does not exist."), 404);
        }

        // Verify the transfer belongs to the user's branch (origin or destination)
        if (entity.SucursalOrigenId != userSucursalId && entity.SucursalDestinoId != userSucursalId)
        {
            return Result.Failure<TransferenciaDto>(Error.Forbidden("Transferencia.Forbidden", "No tiene permisos para acceder a esta transferencia ya que no pertenece a la sucursal de origen ni destino."));
        }

        List<DetalleTransferenciaDto> detallesDto = [.. entity.Detalles.Select(d => new DetalleTransferenciaDto(
            d.Id,
            d.LoteId,
            d.Lote?.NumeroLoteMfr ?? "Desconocido",
            d.CantidadEnviada,
            d.CantidadRecibida
        ))];

        var solicitud = await (from linea in context.LineasSolicitudTransferencia
                               join medicamento in context.Medicamentos on linea.ProductoId equals medicamento.Id
                               join unidad in context.UnidadesMedida on medicamento.UnidadBaseId equals unidad.Id
                               from presentacion in context.PresentacionesVenta.Where(p => p.Id == linea.PresentacionId).DefaultIfEmpty()
                               where linea.TransferenciaId == entity.Id
                               select new LineaSolicitadaDto(linea.ProductoId, linea.PresentacionId, medicamento.NombreComercial, presentacion == null ? unidad.Descripcion : presentacion.Descripcion,
                                   linea.UnidadesPorPresentacion, linea.CantidadSolicitada, linea.CantidadAceptada)).ToListAsync(cancellationToken);
        var retorno = await context.Transferencias.Where(cab => cab.TransferenciaOriginalId == entity.Id).OrderByDescending(cab => cab.CreatedAt).FirstOrDefaultAsync(cancellationToken);
        var dto = new TransferenciaDto(
            entity.Id,
            entity.SucursalOrigenId,
            entity.SucursalOrigen?.Nombre ?? "Desconocida",
            entity.SucursalDestinoId,
            entity.SucursalDestino?.Nombre ?? "Desconocida",
            entity.EstadoAl(DateTimeOffset.UtcNow).ToString(),
            entity.EmpleadoEmisorId,
            entity.EmpleadoEmisor != null ? $"{entity.EmpleadoEmisor.Nombres} {entity.EmpleadoEmisor.Apellido_Paterno}" : "Desconocido",
            entity.EmpleadoReceptorId,
            entity.EmpleadoReceptor != null ? $"{entity.EmpleadoReceptor.Nombres} {entity.EmpleadoReceptor.Apellido_Paterno}" : null,
            entity.FechaDespacho,
            entity.FechaRecepcion,
            detallesDto, entity.SucursalIniciadoraId, entity.VenceEl, entity.MotivoCierre, solicitud, entity.TransferenciaOriginalId, retorno?.Id, retorno?.EstadoAl(DateTimeOffset.UtcNow).ToString()
        );

        return Result.Success(dto);
    }
}
