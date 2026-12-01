using SOFIA.Application.Transferencias;
using SOFIA.Application.Transferencias.Queries.GetOpcionesTransferencia;
using SOFIA.Application.Transferencias.Commands.SolicitarTransferencia;
using SOFIA.Application.Transferencias.Commands.AceptarTransferencia;
using SOFIA.Application.Transferencias.Commands.DespacharTransferencia;
using SOFIA.Application.Transferencias.Commands.RecibirTransferencia;
using SOFIA.Application.Transferencias.Commands.CancelarTransferencia;
using SOFIA.Application.Transferencias.Queries.GetTransferenciaById;
using SOFIA.Application.Transferencias.Queries.GetTransferencias;
using SOFIA.Application.Transferencias.Queries.GetDisponibilidadTransferencia;

namespace SOFIA.API.Controllers;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/[controller]")]
[Authorize]
public class TransferenciasController(ISender sender) : ControllerBase
{
    [HasPermission("Transferencias", "Leer")]
    [HttpPost("exportar")]
    public async Task<IActionResult> Exportar([FromBody] TransferenciaExportRequest request, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetTransferenciasQuery
        {
            SucursalFiltroId = request.SucursalFiltroId,
            Estado = request.Estado,
            RequierenMiAtencion = request.RequierenMiAtencion,
            PageSize = PaginationLimits.MaxPageSize
        }, cancellationToken);
        if (result.IsFailure)
        {
            return result.ToProblemResult();
        }

        if (result.Value!.ExceedsExportLimit())
        {
            return ExportExtensions.TooManyRowsResult();
        }

        var rows = result.Value.Items.Select(item => new object?[] { item.Id.ToString(), item.SucursalOrigenNombre, item.SucursalDestinoNombre,
            request.Estados.GetValueOrDefault(item.EstadoLogistico, item.EstadoLogistico), item.FechaDespacho?.ToString(request.DateFormat), item.FechaRecepcion?.ToString(request.DateFormat) });
        return File(SOFIA.Infrastructure.Excel.ExcelTemplateGenerator.GenerateReport(request.Headers, rows), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "transferencias.xlsx");
    }

    public sealed record TransferenciaExportRequest([ExportHeaders] string[] Headers, [ExportDateFormat] string DateFormat, Dictionary<string, string> Estados,
        Guid? SucursalFiltroId, Domain.Enums.EstadoLogistico? Estado, bool RequierenMiAtencion);

    [HasPermission("Transferencias", "Leer")]
    [HttpGet("opciones")]
    public async Task<IActionResult> Opciones([FromQuery] GetOpcionesTransferenciaQuery query) =>
        (await sender.Send(query)).ToActionResult();

    [HasPermission("Transferencias", "Leer")]
    [HttpGet("disponibilidad")]
    public async Task<IActionResult> GetDisponibilidad([FromQuery] GetDisponibilidadTransferenciaQuery query) =>
        (await sender.Send(query)).ToActionResult();

    [HasPermission("Transferencias", "Leer")]
    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] GetTransferenciasQuery query)
    {
        var result = await sender.Send(query);
        return result.ToActionResult();
    }

    [HasPermission("Transferencias", "Leer")]
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById(Guid id)
    {
        var result = await sender.Send(new GetTransferenciaByIdQuery(id));
        return result.ToActionResult();
    }

    [HasPermission("Transferencias", "Crear")]
    [HttpPost("{id:guid}/retorno")]
    public async Task<IActionResult> Retorno(Guid id) =>
        (await sender.Send(new Application.Transferencias.Commands.SolicitarRetorno.SolicitarRetornoCommand(id))).ToActionResult();

    [HasPermission("Transferencias", "Crear")]
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] SolicitarTransferenciaCommand command)
    {
        var result = await sender.Send(command);
        return result.IsSuccess
            ? CreatedAtAction(nameof(GetById), new { id = result.Value }, result.Value)
            : result.ToProblemResult();
    }

    [HasPermission("Transferencias", "Actualizar")]
    [HttpPut("{id:guid}/modificar")]
    public async Task<IActionResult> Modificar(Guid id, [FromBody] List<CantidadPresentacionDto> lineas) =>
        (await sender.Send(new Application.Transferencias.Commands.ModificarTransferencia.ModificarTransferenciaCommand(id, lineas))).ToActionResult();

    [HasPermission("Transferencias", "Actualizar")]
    [HttpPut("{id:guid}/aceptar")]
    public async Task<IActionResult> Aceptar(Guid id, [FromBody] List<CantidadPresentacionDto> lineas) =>
        (await sender.Send(new AceptarTransferenciaCommand(id, lineas))).ToActionResult();

    [HasPermission("Transferencias", "Actualizar")]
    [HttpPut("{id:guid}/despachar")]
    public async Task<IActionResult> Despachar(Guid id, [FromBody] List<LoteDespachoDto> lotes)
    {
        var result = await sender.Send(new DespacharTransferenciaCommand(id, lotes));
        return result.ToActionResult();
    }

    [HasPermission("Transferencias", "Actualizar")]
    [HttpPut("{id:guid}/recibir")]
    public async Task<IActionResult> Recibir(Guid id, [FromBody] List<RecepcionLoteInputDto> recepciones)
    {
        var result = await sender.Send(new RecibirTransferenciaCommand(id, recepciones));
        return result.ToActionResult();
    }

    [HasPermission("Transferencias", "Actualizar")]
    [HttpPut("{id:guid}/cerrar-diferencia")]
    public async Task<IActionResult> CerrarDiferencia(Guid id, [FromBody] MotivoTransferencia body) =>
        (await sender.Send(new CancelarTransferenciaCommand(id, body.Motivo, true))).ToActionResult();

    public sealed record MotivoTransferencia(string Motivo);

    [HasPermission("Transferencias", "Actualizar")]
    [HttpPut("{id:guid}/cancelar")]
    public async Task<IActionResult> Cancelar(Guid id, [FromBody] MotivoTransferencia body)
    {
        var result = await sender.Send(new CancelarTransferenciaCommand(id, body.Motivo));
        return result.ToActionResult();
    }
}
