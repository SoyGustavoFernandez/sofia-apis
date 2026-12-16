using SOFIA.Application.Common.Excel;
using SOFIA.Application.Proveedores.Commands.CargaMasivaProveedores;
using SOFIA.Application.Proveedores.Commands.CreateProveedor;
using SOFIA.Application.Proveedores.Commands.DeleteProveedor;
using SOFIA.Application.Proveedores.Commands.ActualizarPrecioProveedor;
using SOFIA.Application.Proveedores.Commands.RegistrarPrecioProveedor;
using SOFIA.Application.Proveedores.Commands.UpdateProveedor;
using SOFIA.Application.Proveedores.Queries.GetPreciosProveedor;
using SOFIA.Application.Proveedores.Queries.GetProveedorById;
using SOFIA.Application.Proveedores.Queries.GetProveedores;
using SOFIA.Application.Proveedores.Queries.PreviewImportProveedores;
using SOFIA.Infrastructure.Excel;

namespace SOFIA.Api.Controllers;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/[controller]")]
public class ProveedoresController(ISender sender, IExcelReaderService excelReader) : ControllerBase
{
    [HasPermission("Proveedores", "Crear")]
    [HttpPost]
    public async Task<IActionResult> CreateProveedor([FromBody] CreateProveedorCommand request)
    {
        var result = await sender.Send(request);
        return result.ToActionResult();
    }

    [HasPermission("Proveedores", "RegistrarPrecioProveedor")]
    [HttpPost("precios")]
    public async Task<IActionResult> RegistrarPrecioProveedor([FromBody] RegistrarPrecioProveedorCommand request)
    {
        var result = await sender.Send(request);
        return result.ToActionResult();
    }

    // Editing the current price is part of managing prices, so it shares the permission to register them
    [HasPermission("Proveedores", "RegistrarPrecioProveedor")]
    [HttpPut("precios/{id:guid}")]
    public async Task<IActionResult> ActualizarPrecioProveedor(Guid id, [FromBody] ActualizarPrecioProveedorCommand command)
    {
        var result = await sender.Send(command with { Id = id });
        return result.ToActionResult();
    }

    [HasPermission("Proveedores", "Leer")]
    [HttpGet]
    public async Task<IActionResult> GetProveedores([FromQuery] GetProveedoresQuery request)
    {
        var result = await sender.Send(request);
        return result.ToActionResult();
    }

    [HttpGet("{id:guid}")]
    [HasPermission("Proveedores", "Leer")]
    public async Task<IActionResult> GetProveedorById(Guid id)
    {
        var result = await sender.Send(new GetProveedorByIdQuery(id));
        return result.ToActionResult();
    }

    [HttpGet("{id:guid}/precios")]
    [HasPermission("Proveedores", "Leer")]
    public async Task<IActionResult> GetPreciosProveedor(Guid id, [FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 10)
    {
        var result = await sender.Send(new GetPreciosProveedorQuery(id, pageNumber, pageSize));
        return result.ToActionResult();
    }

    [HttpPut("{id:guid}")]
    [HasPermission("Proveedores", "Actualizar")]
    public async Task<IActionResult> UpdateProveedor(Guid id, [FromBody] UpdateProveedorCommand command)
    {
        command = command with { Id = id };
        var result = await sender.Send(command);
        return result.ToActionResult();
    }

    [HttpDelete("{id:guid}")]
    [HasPermission("Proveedores", "Eliminar")]
    public async Task<IActionResult> DeleteProveedor(Guid id)
    {
        var result = await sender.Send(new DeleteProveedorCommand(id));
        return result.ToActionResult();
    }

    [HasPermission("Proveedores", "Leer")]
    [HttpPost("exportar")]
    public async Task<IActionResult> Exportar([FromBody] ProveedorExportRequest request)
    {
        var result = await sender.Send(new GetProveedoresQuery
        {
            RazonSocial = request.RazonSocial,
            TaxId = request.TaxId,
            TasaCumplimientoDesde = request.TasaCumplimientoDesde,
            TasaCumplimientoHasta = request.TasaCumplimientoHasta,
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
            p.RazonSocial,
            p.TaxId,
            p.TasaCumplimiento,
        });
        var bytes = ExcelTemplateGenerator.GenerateReport(request.Headers, rows);
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "proveedores.xlsx");
    }

    [HasPermission("Proveedores", "Crear")]
    [HttpGet("plantilla")]
    public IActionResult GetPlantilla()
    {
        var columns = new[] { "RazonSocial", "TaxId", "TerminosFinancieros", "CalificacionEsg", "TasaCumplimiento" };
        var bytes = ExcelTemplateGenerator.GenerateTemplate(columns);
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "plantilla-proveedores.xlsx");
    }

    [HasPermission("Proveedores", "Crear")]
    [HttpPost("previsualizar")]
    [RequestSizeLimit(ImportLimits.MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = ImportLimits.MaxRequestBytes)]
    public async Task<IActionResult> Previsualizar(IFormFile file, CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            return BadRequest("Debe adjuntar un archivo Excel.");
        }

        var columns = new[] { "RazonSocial", "TaxId", "TerminosFinancieros", "CalificacionEsg", "TasaCumplimiento" };
        using var stream = file.OpenReadStream();
        var rows = excelReader.ReadRows(stream, columns, file.FileName);
        var result = await sender.Send(new PreviewImportProveedoresQuery(rows), cancellationToken);
        return Ok(result);
    }

    [HasPermission("Proveedores", "Crear")]
    [HttpPost("carga-masiva")]
    [RequestSizeLimit(ImportLimits.MaxRequestBytes)]
    public async Task<IActionResult> CargaMasiva([FromBody] List<ProveedorImportRow> rows, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new CargaMasivaProveedoresCommand(rows), cancellationToken);
        return result.IsSuccess ? Ok(new { savedCount = result.Value }) : result.ToProblemResult();
    }
}

public record ProveedorExportRequest([ExportHeaders] string[] Headers, string? RazonSocial, string? TaxId, decimal? TasaCumplimientoDesde, decimal? TasaCumplimientoHasta);
