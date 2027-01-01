using SOFIA.Application.Compras.Commands;
using SOFIA.Application.Compras.Queries;

namespace SOFIA.Api.Controllers;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/[controller]")]
public class ComprasController(ISender sender) : ControllerBase
{
    [HttpGet]
    [HasPermission("Compras", "Leer")]
    public async Task<IActionResult> GetOrdenes([FromQuery] GetOrdenesCompraQuery query)
    {
        var result = await sender.Send(query);
        return result.ToActionResult();
    }

    [HttpGet("{id:guid}")]
    [HasPermission("Compras", "Leer")]
    public async Task<IActionResult> GetById(Guid id)
    {
        var result = await sender.Send(new GetOrdenCompraByIdQuery(id));
        return result.ToActionResult();
    }

    [HttpGet("sugerencias")]
    [HasPermission("Compras", "Leer")]
    public async Task<IActionResult> GetSugerencias([FromQuery] List<Guid> productoIds)
    {
        var result = await sender.Send(new GetSugerenciasProveedorQuery(productoIds));
        return result.ToActionResult();
    }

    [HttpGet("por-reponer")]
    [HasPermission("Compras", "Leer")]
    public async Task<IActionResult> GetPorReponer([FromQuery] Guid sucursalId)
    {
        var result = await sender.Send(new GetPorReponerQuery(sucursalId));
        return result.ToActionResult();
    }

    [HttpPost("por-reponer/generar")]
    [HasPermission("Compras", "Crear")]
    public async Task<IActionResult> GenerarPedidos([FromBody] GenerarPedidosCommand command)
    {
        var result = await sender.Send(command);
        return result.ToActionResult();
    }

    [HttpPut("stock-minimo")]
    [HasPermission("Inventarios", "Actualizar")]
    public async Task<IActionResult> GuardarStockMinimo([FromBody] GuardarStockMinimoCommand command)
    {
        var result = await sender.Send(command);
        return result.ToActionResult();
    }

    [HttpGet("{id:guid}/devoluciones")]
    [HasPermission("Compras", "Leer")]
    public async Task<IActionResult> GetDevoluciones(Guid id)
    {
        var result = await sender.Send(new GetDevolucionesDeOrdenQuery(id));
        return result.ToActionResult();
    }

    [HttpPost("{id:guid}/devoluciones")]
    [HasPermission("Compras", "Devolver")]
    public async Task<IActionResult> Devolver(Guid id, [FromBody] DevolverAProveedorCommand command)
    {
        var result = await sender.Send(command with { OrdenId = id });
        return result.ToActionResult();
    }

    [HttpGet("devoluciones/{devolucionId:guid}/pdf")]
    [HasPermission("Compras", "Leer")]
    public async Task<IActionResult> GetDevolucionPdf(Guid devolucionId)
    {
        var result = await sender.Send(new GetDevolucionProveedorPdfQuery(devolucionId));
        return result.IsSuccess
            ? File(result.Value!.Contenido, "application/pdf", result.Value.Nombre)
            : result.ToProblemResult();
    }

    [HttpGet("{id:guid}/pdf")]
    [HasPermission("Compras", "Leer")]
    public async Task<IActionResult> GetPdf(Guid id)
    {
        var result = await sender.Send(new GetOrdenCompraPdfQuery(id));
        return result.IsSuccess
            ? File(result.Value!.Contenido, "application/pdf", result.Value.Nombre)
            : result.ToProblemResult();
    }

    [HttpPost]
    [HasPermission("Compras", "Crear")]
    public async Task<IActionResult> Crear([FromBody] CrearOrdenCompraCommand command)
    {
        var result = await sender.Send(command);
        return result.ToActionResult();
    }

    [HttpPut("{id:guid}")]
    [HasPermission("Compras", "Actualizar")]
    public async Task<IActionResult> Editar(Guid id, [FromBody] EditarOrdenCompraCommand command)
    {
        var result = await sender.Send(command with { Id = id });
        return result.ToActionResult();
    }

    [HttpPost("{id:guid}/enviar")]
    [HasPermission("Compras", "Actualizar")]
    public async Task<IActionResult> Enviar(Guid id)
    {
        var result = await sender.Send(new EnviarOrdenCompraCommand(id));
        return result.ToActionResult();
    }

    [HttpPost("{id:guid}/anular")]
    [HasPermission("Compras", "Anular")]
    public async Task<IActionResult> Anular(Guid id)
    {
        var result = await sender.Send(new AnularOrdenCompraCommand(id));
        return result.ToActionResult();
    }

    [HttpPost("{id:guid}/recepciones")]
    [HasPermission("Compras", "Recibir")]
    public async Task<IActionResult> Recibir(Guid id, [FromBody] RecibirOrdenCompraCommand command)
    {
        var result = await sender.Send(command with { Id = id });
        return result.ToActionResult();
    }

    [HttpPost("{id:guid}/cerrar")]
    [HasPermission("Compras", "Recibir")]
    public async Task<IActionResult> Cerrar(Guid id)
    {
        var result = await sender.Send(new CerrarOrdenCompraCommand(id));
        return result.ToActionResult();
    }
}
