using SOFIA.Application.Common.Excel;
using SOFIA.Application.DIGEMID.Commands.AislarLoteCuarentena;
using SOFIA.Application.DIGEMID.Commands.CargaMasivaDigemid;
using SOFIA.Application.DIGEMID.Commands.CreateDigemidProducto;
using SOFIA.Application.DIGEMID.Commands.DeleteDigemidProducto;
using SOFIA.Application.DIGEMID.Commands.GenerarActaDestruccion;
using SOFIA.Application.DIGEMID.Commands.ResolverCuarentena;
using SOFIA.Application.DIGEMID.Commands.UpdateDigemidProducto;
using SOFIA.Application.DIGEMID.Queries.GetCuarentena;
using SOFIA.Application.DIGEMID.Queries.GetDigemidCatalogo;
using SOFIA.Application.DIGEMID.Queries.GetDigemidCatalogoById;
using SOFIA.Application.DIGEMID.Queries.PreviewImportDigemid;
using SOFIA.Domain.Enums;
using SOFIA.Infrastructure.Excel;

namespace SOFIA.Api.Controllers;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/[controller]")]
public class DigemidController(ISender sender, IExcelReaderService excelReader) : ControllerBase
{
    [HasPermission("DIGEMID", "AislarLoteCuarentena")]
    [HttpPost("cuarentena")]
    public async Task<IActionResult> AislarLoteCuarentena([FromBody] AislarLoteCuarentenaCommand request)
    {
        var result = await sender.Send(request);
        return result.IsSuccess ? Ok(result.Value) : result.ToProblemResult();
    }

    [HasPermission("DIGEMID", "ResolverCuarentena")]
    [HttpPost("cuarentena/resolver")]
    public async Task<IActionResult> ResolverCuarentena([FromBody] ResolverCuarentenaCommand command)
    {
        var result = await sender.Send(command);
        return result.IsSuccess ? Ok(result.Value) : result.ToProblemResult();
    }

    [HasPermission("DIGEMID", "Leer")]
    [HttpPost("cuarentena/exportar")]
    public async Task<IActionResult> ExportarCuarentena([FromBody] CuarentenaExportRequest request, CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new GetCuarentenaQuery(
                request.SucursalId, request.EstadoResolucion, request.FechaInicio, request.FechaFin, 1, PaginationLimits.MaxPageSize,
                request.ProductoNombre, request.NumeroLote, request.EsDevolucion),
            cancellationToken);
        if (!result.IsSuccess)
        {
            return result.ToProblemResult();
        }

        if (result.Value.ExceedsExportLimit())
        {
            return ExportExtensions.TooManyRowsResult();
        }

        var estados = EstadoResolucionCuarentena.Validos.ToList();
        var rows = result.Value.Items.Select(q => new object?[]
        {
            q.SucursalNombre,
            q.ProductoNombre,
            q.NumeroLote,
            q.CantidadAislada,
            q.MotivoAislamiento,
            request.Origenes.ElementAtOrDefault(q.EsDevolucion ? 1 : 0),
            request.Estados.ElementAtOrDefault(estados.IndexOf(q.EstadoResolucion)) ?? q.EstadoResolucion,
            q.FechaIngresoCuarentena.ToString(request.DateFormat),
        });
        var bytes = ExcelTemplateGenerator.GenerateReport(request.Headers, rows);
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "cuarentena.xlsx");
    }

    [HasPermission("DIGEMID", "GenerarActaDestruccion")]
    [HttpPost("acta-destruccion")]
    public async Task<IActionResult> GenerarActaDestruccion([FromBody] GenerarActaDestruccionCommand request)
    {
        var result = await sender.Send(request);
        return result.IsSuccess ? Ok(result.Value) : result.ToProblemResult();
    }

    [HasPermission("DIGEMID", "Leer")]
    [HttpGet("cuarentena")]
    public async Task<IActionResult> GetCuarentena([FromQuery] Guid? sucursalId, [FromQuery] string? estadoResolucion, [FromQuery] DateTime? fechaInicio, [FromQuery] DateTime? fechaFin, [FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 10, [FromQuery] string? productoNombre = null, [FromQuery] string? numeroLote = null, [FromQuery] bool? esDevolucion = null)
    {
        var query = new GetCuarentenaQuery(sucursalId, estadoResolucion, fechaInicio, fechaFin, pageNumber, pageSize, productoNombre, numeroLote, esDevolucion);
        var result = await sender.Send(query);
        return result.IsSuccess ? Ok(result.Value) : result.ToProblemResult();
    }

    [HasPermission("DIGEMID", "Leer")]
    [HttpGet("actas")]
    public async Task<IActionResult> GetActas([FromQuery] DateTime? fechaInicio, [FromQuery] DateTime? fechaFin, [FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 10)
    {
        var query = new Application.DIGEMID.Queries.GetActas.GetActasQuery(fechaInicio, fechaFin, pageNumber, pageSize);
        var result = await sender.Send(query);
        return result.IsSuccess ? Ok(result.Value) : result.ToProblemResult();
    }

    [HasPermission("DIGEMID", "Leer")]
    [HttpGet("catalogo")]
    public async Task<IActionResult> GetCatalogo([FromQuery] GetDigemidCatalogoQuery query)
    {
        var result = await sender.Send(query);
        return result.ToActionResult();
    }

    [HasPermission("DIGEMID", "Leer")]
    [HttpGet("catalogo/{id:guid}")]
    public async Task<IActionResult> GetCatalogoById(Guid id)
    {
        var result = await sender.Send(new GetDigemidCatalogoByIdQuery(id));
        return result.ToActionResult();
    }

    [HasPermission("DIGEMID", "Crear")]
    [HttpPost("catalogo")]
    public async Task<IActionResult> CreateCatalogo([FromBody] CreateDigemidProductoCommand command)
    {
        var result = await sender.Send(command);
        return result.IsSuccess
            ? CreatedAtAction(nameof(GetCatalogoById), new { id = result.Value }, result.Value)
            : result.ToProblemResult();
    }

    [HasPermission("DIGEMID", "Actualizar")]
    [HttpPut("catalogo/{id:guid}")]
    public async Task<IActionResult> UpdateCatalogo(Guid id, [FromBody] UpdateDigemidProductoCommand command)
    {
        command = command with { Id = id };
        var result = await sender.Send(command);
        return result.ToActionResult();
    }

    [HasPermission("DIGEMID", "Eliminar")]
    [HttpDelete("catalogo/{id:guid}")]
    public async Task<IActionResult> DeleteCatalogo(Guid id)
    {
        var result = await sender.Send(new DeleteDigemidProductoCommand(id));
        return result.ToActionResult();
    }

    [HasPermission("DIGEMID", "Crear")]
    [HttpGet("catalogo/plantilla")]
    public IActionResult GetPlantilla()
    {
        var columns = new[] { "CodProd", "NomProd", "Concent", "FormaFarmaceutica", "Fraccion", "RegistroSanitario", "Titular", "Estado" };
        var bytes = ExcelTemplateGenerator.GenerateTemplate(columns);
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "plantilla-digemid.xlsx");
    }

    [HasPermission("DIGEMID", "Crear")]
    [HttpPost("catalogo/previsualizar")]
    [RequestSizeLimit(ImportLimits.MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = ImportLimits.MaxRequestBytes)]
    public async Task<IActionResult> Previsualizar(IFormFile file, CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            return BadRequest("Debe adjuntar un archivo Excel.");
        }

        var columns = new[] { "CodProd", "NomProd", "Concent", "FormaFarmaceutica", "Fraccion", "RegistroSanitario", "Titular", "Estado" };
        using var stream = file.OpenReadStream();
        var rows = excelReader.ReadRows(stream, columns, file.FileName);
        var result = await sender.Send(new PreviewImportDigemidQuery(rows), cancellationToken);
        return Ok(result);
    }

    [HasPermission("DIGEMID", "Crear")]
    [HttpPost("catalogo/carga-masiva")]
    [RequestSizeLimit(ImportLimits.MaxRequestBytes)]
    public async Task<IActionResult> CargaMasiva([FromBody] List<DigemidImportRow> rows, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new CargaMasivaDigemidCommand(rows), cancellationToken);
        return result.IsSuccess ? Ok(new { savedCount = result.Value }) : result.ToProblemResult();
    }

    [HasPermission("DIGEMID", "Leer")]
    [HttpPost("catalogo/exportar")]
    public async Task<IActionResult> ExportarCatalogo([FromBody] DigemidCatalogoExportRequest request)
    {
        var result = await sender.Send(new GetDigemidCatalogoQuery
        {
            CodProd = request.CodProd,
            NomProd = request.NomProd,
            PageSize = PaginationLimits.MaxPageSize,
        });
        if (!result.IsSuccess)
        {
            return result.ToProblemResult();
        }

        if (result.Value.ExceedsExportLimit())
        {
            return ExportExtensions.TooManyRowsResult();
        }

        var rows = result.Value.Items.Select(p => new object?[]
        {
            p.CodProd,
            p.NomProd,
            p.FormaFarmaceutica,
            p.Estado,
        });
        var bytes = ExcelTemplateGenerator.GenerateReport(request.Headers, rows);
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "digemid-catalogo.xlsx");
    }
}

public record CuarentenaExportRequest(
    [ExportHeaders] string[] Headers,
    [ExportDateFormat] string DateFormat,
    [ExportHeaders] string[] Origenes,
    [ExportHeaders] string[] Estados,
    Guid? SucursalId,
    string? EstadoResolucion,
    DateTime? FechaInicio,
    DateTime? FechaFin,
    string? ProductoNombre,
    string? NumeroLote,
    bool? EsDevolucion);

public record DigemidCatalogoExportRequest(
    [ExportHeaders] string[] Headers,
    string? CodProd,
    string? NomProd);
