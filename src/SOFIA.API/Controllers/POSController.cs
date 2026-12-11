using SOFIA.Application.POS.Commands.AperturarCaja;
using SOFIA.Application.POS.Commands.CerrarCaja;
using SOFIA.Infrastructure.Excel;

namespace SOFIA.Api.Controllers;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/[controller]")]
public class PosController(ISender sender) : ControllerBase
{

    [HasPermission("POS", "AperturarCaja")]
    [HttpPost("apertura")]
    public async Task<IActionResult> AperturarCaja([FromBody] AperturarCajaCommand request)
    {
        var result = await sender.Send(request);
        return result.ToActionResult();
    }
    [HasPermission("POS", "CerrarCaja")]
    [HttpPost("cierre")]
    public async Task<IActionResult> CerrarCaja([FromBody] CerrarCajaCommand request)
    {
        var result = await sender.Send(request);
        return result.IsSuccess ? Ok(result.Value) : result.ToProblemResult();
    }

    [HasPermission("POS", "Leer")]
    [HttpGet("sesiones")]
    public async Task<IActionResult> GetSesiones([FromQuery] Guid? sucursalId, [FromQuery] Domain.Enums.EstadoSesion? estadoSesion, [FromQuery] DateTime? fechaInicio, [FromQuery] DateTime? fechaFin, [FromQuery] Guid? empleadoId, [FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 10)
    {
        var query = new Application.POS.Queries.GetSesiones.GetSesionesQuery(sucursalId, estadoSesion, fechaInicio, fechaFin, pageNumber, pageSize, empleadoId);
        var result = await sender.Send(query);
        return result.IsSuccess ? Ok(result.Value) : result.ToProblemResult();
    }

    [HttpGet("{id}")]
    [HasPermission("POS", "Leer")]
    public async Task<IActionResult> GetSesionCajaById(Guid id)
    {
        var result = await sender.Send(new Application.POS.Queries.GetSesionById.GetSesionByIdQuery(id));
        return !result.IsSuccess ? result.ToProblemResult() : Ok(result);
    }

    [HasPermission("POS", "Leer")]
    [HttpPost("sesiones/exportar")]
    public async Task<IActionResult> ExportarSesiones([FromBody] SesionCajaExportRequest request, CancellationToken cancellationToken)
    {
        var query = new Application.POS.Queries.GetSesiones.GetSesionesQuery(
            request.SucursalId, request.EstadoSesion, request.FechaInicio, request.FechaFin, 1, PaginationLimits.MaxPageSize);
        var result = await sender.Send(query, cancellationToken);
        if (!result.IsSuccess)
        {
            return result.ToProblemResult();
        }

        if (result.Value.ExceedsExportLimit())
        {
            return ExportExtensions.TooManyRowsResult();
        }

        var rows = result.Value.Items.Select(s => new object?[]
        {
            s.SucursalNombre,
            s.EmpleadoNombre,
            s.FechaHoraApertura.ToPeruString(request.DateFormat),
            s.FechaHoraCierre.ToPeruString(request.DateFormat),
            s.MontoAperturaEfectivo,
            s.MontoCierreDeclarado,
            s.MontoCierreCalculado,
            s.DiferenciaArqueo,
            s.EstadoSesion.ToString(),
        });

        var bytes = ExcelTemplateGenerator.GenerateReport(request.Headers, rows);
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "sesiones-caja.xlsx");
    }
}

public record SesionCajaExportRequest(
    [ExportHeaders] string[] Headers,
    [ExportDateFormat] string DateFormat,
    Guid? SucursalId,
    Domain.Enums.EstadoSesion? EstadoSesion,
    DateTime? FechaInicio,
    DateTime? FechaFin);
