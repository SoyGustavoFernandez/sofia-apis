using SOFIA.Application.Auditoria.Commands.AnonimizarDatos;
using SOFIA.Application.Auditoria.Queries.GetAuditoria;
using SOFIA.Application.Auditoria.Queries.GetAuditoriaById;
using SOFIA.Infrastructure.Excel;

namespace SOFIA.Api.Controllers;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/[controller]")]
public class AuditoriaController(ISender sender) : ControllerBase
{
    [HasPermission("Auditoria", "Leer")]
    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] GetAuditoriaQuery query)
    {
        var result = await sender.Send(query);
        return result.ToActionResult();
    }

    [HasPermission("Auditoria", "Leer")]
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById(Guid id)
    {
        var result = await sender.Send(new GetAuditoriaByIdQuery(id));
        return result.ToActionResult();
    }

    [HasPermission("Auditoria", "Leer")]
    [HttpGet("tipos-accion")]
    public IActionResult GetTiposAccion() => Ok(AuditEventos.Todos);

    [HasPermission("Auditoria", "Leer")]
    [HttpPost("exportar")]
    public async Task<IActionResult> Exportar([FromBody] AuditoriaExportRequest request, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetAuditoriaQuery
        {
            FechaInicio = request.FechaInicio,
            FechaFin = request.FechaFin,
            EmpleadoId = request.EmpleadoId,
            TipoAccion = request.TipoAccion,
            PageSize = PaginationLimits.MaxPageSize,
        }, cancellationToken);
        if (!result.IsSuccess)
        {
            return result.ToProblemResult();
        }

        if (result.Value.ExceedsExportLimit())
        {
            return ExportExtensions.TooManyRowsResult();
        }

        var rows = result.Value.Items.Select(e => new object?[]
        {
            e.FechaHoraEvento.ToPeruString(request.DateFormat + " HH:mm:ss"),
            e.EmpleadoNombre,
            request.AccionLabels.GetValueOrDefault(e.TipoAccion, e.TipoAccion),
            e.TablaAfectada,
            e.RegistroIdAfectado.ToString(),
            e.DireccionIp,
        });

        var bytes = ExcelTemplateGenerator.GenerateReport(request.Headers, rows);
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "auditoria.xlsx");
    }

    [HasPermission("Auditoria", "AnonimizarDatos")]
    [HttpPost("anonimizar")]
    public async Task<IActionResult> AnonimizarDatos([FromBody] AnonimizarDatosCommand request)
    {
        var result = await sender.Send(request);
        return result.ToActionResult();
    }
}

public record AuditoriaExportRequest(
    [ExportHeaders] string[] Headers,
    [ExportDateFormat] string DateFormat,
    Dictionary<string, string> AccionLabels,
    DateTime? FechaInicio,
    DateTime? FechaFin,
    Guid? EmpleadoId,
    string? TipoAccion);
