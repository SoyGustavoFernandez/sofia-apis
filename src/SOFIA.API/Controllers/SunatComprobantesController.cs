using SOFIA.Application.Sunat.Commands.ReintentarEnvioSunat;
using SOFIA.Application.Sunat.Queries.GetSunatArchivo;
using SOFIA.Application.Sunat.Queries.GetSunatEstadoComprobante;

namespace SOFIA.API.Controllers;

// Tax status and files of a comprobante, scoped like sales: own company and own branch
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/sunat/comprobantes")]
public class SunatComprobantesController(ISender sender) : ControllerBase
{
    [HasPermission("Ventas", "Leer")]
    [HttpGet("{id:guid}/estado")]
    public async Task<IActionResult> GetEstado(Guid id, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetSunatEstadoComprobanteQuery(id), cancellationToken);
        return result.ToActionResult();
    }

    [HasPermission("Ventas", "Leer")]
    [HttpGet("{id:guid}/pdf")]
    public Task<IActionResult> GetPdf(Guid id, [FromQuery] string? format, CancellationToken cancellationToken) =>
        DescargarAsync(new GetSunatArchivoQuery(id, TipoArchivoSunat.Pdf, format), cancellationToken);

    [HasPermission("Ventas", "Leer")]
    [HttpGet("{id:guid}/xml")]
    public Task<IActionResult> GetXml(Guid id, CancellationToken cancellationToken) =>
        DescargarAsync(new GetSunatArchivoQuery(id, TipoArchivoSunat.Xml), cancellationToken);

    [HasPermission("Ventas", "Leer")]
    [HttpGet("{id:guid}/cdr")]
    public Task<IActionResult> GetCdr(Guid id, CancellationToken cancellationToken) =>
        DescargarAsync(new GetSunatArchivoQuery(id, TipoArchivoSunat.Cdr), cancellationToken);

    [HasPermission("Ventas", "Actualizar")]
    [HttpPost("{id:guid}/reintentar")]
    public async Task<IActionResult> Reintentar(Guid id, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new ReintentarEnvioSunatCommand(id), cancellationToken);
        return result.ToActionResult();
    }

    private async Task<IActionResult> DescargarAsync(GetSunatArchivoQuery query, CancellationToken cancellationToken)
    {
        var result = await sender.Send(query, cancellationToken);
        return result.IsSuccess ? File(result.Value.Content, result.Value.ContentType, result.Value.FileName) : result.ToProblemResult();
    }
}
