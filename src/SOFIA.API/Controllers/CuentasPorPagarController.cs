using SOFIA.Application.CuentasPorPagar;

namespace SOFIA.Api.Controllers;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/[controller]")]
public class CuentasPorPagarController(ISender sender) : ControllerBase
{
    [HttpGet]
    [HasPermission("CuentasPorPagar", "Leer")]
    public async Task<IActionResult> GetCuentas([FromQuery] GetCuentasPorPagarQuery query)
    {
        var result = await sender.Send(query);
        return result.ToActionResult();
    }

    [HttpGet("resumen")]
    [HasPermission("CuentasPorPagar", "Leer")]
    public async Task<IActionResult> GetResumen()
    {
        var result = await sender.Send(new GetResumenPorPagarQuery());
        return result.ToActionResult();
    }

    [HttpGet("{id:guid}")]
    [HasPermission("CuentasPorPagar", "Leer")]
    public async Task<IActionResult> GetById(Guid id)
    {
        var result = await sender.Send(new GetCuentaPorPagarByIdQuery(id));
        return result.ToActionResult();
    }

    [HttpPost("{id:guid}/pagos")]
    [HasPermission("CuentasPorPagar", "RegistrarPago")]
    public async Task<IActionResult> RegistrarPago(Guid id, [FromBody] RegistrarPagoProveedorCommand command)
    {
        var result = await sender.Send(command with { CuentaId = id });
        return result.ToActionResult();
    }

    [HttpPost("{id:guid}/pagos/{pagoId:guid}/anular")]
    [HasPermission("CuentasPorPagar", "AnularPago")]
    public async Task<IActionResult> AnularPago(Guid id, Guid pagoId)
    {
        var result = await sender.Send(new AnularPagoProveedorCommand(id, pagoId));
        return result.ToActionResult();
    }
}
