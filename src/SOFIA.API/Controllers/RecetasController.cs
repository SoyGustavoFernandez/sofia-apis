using SOFIA.Application.Recetas.Commands.DeleteReceta;
using SOFIA.Application.Recetas.Commands.UpdateReceta;
using SOFIA.Application.Recetas.Queries.GetRecetaById;
using SOFIA.Application.Recetas.Commands.CreateReceta;
using SOFIA.Application.Recetas.Queries.AnalizarReceta;
using SOFIA.Application.Recetas.Commands.ConfigurarAnalisisRecetaIa;
using SOFIA.Application.Recetas.Queries.GetAnalisisRecetaIa;
using SOFIA.Infrastructure.Excel;
using Microsoft.AspNetCore.RateLimiting;

namespace SOFIA.API.Controllers;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/[controller]")]
public class RecetasController(ISender sender) : ControllerBase
{
    [HasPermission("Recetas", "Crear")]
    [HttpPost]
    public async Task<IActionResult> CreateReceta([FromBody] CreateRecetaCommand request)
    {
        var result = await sender.Send(request);
        return result.IsSuccess ? Ok(result.Value) : result.ToProblemResult();
    }

    [HasPermission("Recetas", "Leer")]
    [HttpGet]
    public async Task<IActionResult> GetRecetas(
        [FromQuery] Guid? clienteId,
        [FromQuery] Guid? medicoId,
        [FromQuery] DateTime? fechaInicio,
        [FromQuery] DateTime? fechaFin,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 10)
    {
        var query = new Application.Recetas.Queries.GetRecetas.GetRecetasQuery(clienteId, medicoId, fechaInicio, fechaFin, pageNumber, pageSize);
        var result = await sender.Send(query);
        return result.IsSuccess ? Ok(result.Value) : result.ToProblemResult();
    }

    [HttpGet("{id}")]
    [HasPermission("Recetas", "Leer")]
    public async Task<IActionResult> GetRecetaById(Guid id)
    {
        var result = await sender.Send(new GetRecetaByIdQuery(id));
        return result.ToActionResult();
    }

    [HttpGet("analisis-ia")]
    [HasPermission("Recetas", "Analizar")]
    public async Task<IActionResult> GetAnalisisIa()
    {
        var result = await sender.Send(new GetAnalisisRecetaIaQuery());
        return result.ToActionResult();
    }

    // The handler additionally requires the Admin role
    [HttpPut("analisis-ia")]
    [HasPermission("Recetas", "Analizar")]
    public async Task<IActionResult> ConfigurarAnalisisIa([FromBody] ConfigurarAnalisisRecetaIaCommand command)
    {
        var result = await sender.Send(command);
        return result.ToActionResult();
    }

    [HttpPost("analizar")]
    [HasPermission("Recetas", "Analizar")]
    [EnableRateLimiting(RateLimitingExtensions.AiPolicy)]
    [RequestSizeLimit(10 * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 10 * 1024 * 1024)]
    public async Task<IActionResult> Analizar(IFormFile imagen, [FromQuery] string? especialidadContexto)
    {
        if (imagen == null || imagen.Length == 0)
        {
            return BadRequest("Image is required.");
        }

        using var stream = imagen.OpenReadStream();
        var query = new AnalizarRecetaQuery(stream, especialidadContexto);
        var result = await sender.Send(query);

        return result.IsSuccess ? Ok(result.Value) : result.ToProblemResult();
    }

    [HttpPut("{id}")]
    [HasPermission("Recetas", "Actualizar")]
    public async Task<IActionResult> UpdateReceta(Guid id, [FromBody] UpdateRecetaCommand command)
    {
        var result = await sender.Send(command with { Id = id });
        return result.ToActionResult();
    }

    [HttpDelete("{id}")]
    [HasPermission("Recetas", "Eliminar")]
    public async Task<IActionResult> DeleteReceta(Guid id)
    {
        var result = await sender.Send(new DeleteRecetaCommand(id));
        return result.ToActionResult();
    }

    [HasPermission("Recetas", "Leer")]
    [HttpPost("exportar")]
    public async Task<IActionResult> ExportarRecetas([FromBody] RecetaExportRequest request, CancellationToken cancellationToken)
    {
        var query = new Application.Recetas.Queries.GetRecetas.GetRecetasQuery(
            request.ClienteId, request.MedicoId, request.FechaInicio, request.FechaFin, 1, PaginationLimits.MaxPageSize);
        var result = await sender.Send(query, cancellationToken);
        if (!result.IsSuccess)
        {
            return result.ToProblemResult();
        }

        if (result.Value.ExceedsExportLimit())
        {
            return ExportExtensions.TooManyRowsResult();
        }

        var rows = result.Value.Items.Select(r => new object?[]
        {
            r.ClienteNombre,
            r.MedicoNombre,
            r.FechaExpedicion.ToString(request.DateFormat),
            r.RepeticionesMax,
            r.IndicacionesUso,
        });

        var bytes = ExcelTemplateGenerator.GenerateReport(request.Headers, rows);
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "recetas-medicas.xlsx");
    }
}

public record RecetaExportRequest(
    [ExportHeaders] string[] Headers,
    [ExportDateFormat] string DateFormat,
    Guid? ClienteId,
    Guid? MedicoId,
    DateTime? FechaInicio,
    DateTime? FechaFin);
