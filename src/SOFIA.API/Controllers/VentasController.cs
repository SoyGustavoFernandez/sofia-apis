using SOFIA.Application.Sunat.Queries.GetSunatEstadoVenta;
using SOFIA.Application.Ventas.Commands.ActualizarVentaPendiente;
using SOFIA.Application.Ventas.Commands.AnularVenta;
using SOFIA.Application.Ventas.Commands.CompletarVenta;
using SOFIA.Application.Ventas.Commands.CreateVenta;
using SOFIA.Application.Ventas.Queries.GetConfiguracionVenta;
using SOFIA.Application.Ventas.Queries.GetLotesDisponiblesVenta;
using SOFIA.Application.Ventas.Queries.GetPresentacionesProductoVenta;
using SOFIA.Application.Ventas.Queries.GetVentaById;
using SOFIA.Application.Ventas.Common;
using SOFIA.Application.Ventas.Queries.GetVentas;
using SOFIA.Domain.Enums;
using SOFIA.Infrastructure.Excel;

using SOFIA.Application.Ventas.Queries.ReporteDescuentos;

namespace SOFIA.API.Controllers;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/[controller]")]
public class VentasController(ISender sender) : ControllerBase
{
    [HasPermission("Ventas", "Leer")]
    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] GetVentasQuery query)
    {
        var result = await sender.Send(query);

        return result.ToActionResult();
    }

    [HasPermission("Ventas", "Leer")]
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById(Guid id)
    {
        var result = await sender.Send(new GetVentaByIdQuery(id));

        return result.ToActionResult();
    }

    // Every comprobante of the sale with its delivery to SUNAT and the branch print format
    [HasPermission("Ventas", "Leer")]
    [HttpGet("{id:guid}/sunat")]
    public async Task<IActionResult> GetEstadoSunat(Guid id, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetSunatEstadoVentaQuery(id), cancellationToken);

        return result.ToActionResult();
    }

    [HasPermission("Ventas", "Crear")]
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateVentaCommand command)
    {
        var result = await sender.Send(command);

        return result.ToActionResult();
    }

    // Selling must not require inventory permissions, so the POS lookups are authorized by Ventas:Crear.
    [HasPermission("Ventas", "Crear")]
    [HttpGet("lotes-disponibles")]
    public async Task<IActionResult> GetLotesDisponibles([FromQuery] GetLotesDisponiblesVentaQuery query)
    {
        var result = await sender.Send(query);

        return result.ToActionResult();
    }

    [HasPermission("Ventas", "Crear")]
    [HttpGet("presentaciones")]
    public async Task<IActionResult> GetPresentaciones([FromQuery] Guid productoId)
    {
        var result = await sender.Send(new GetPresentacionesProductoVentaQuery(productoId));

        return result.ToActionResult();
    }

    // Declared so the permission exists in the catalog; the sale itself enforces it only when a line is discounted
    [HasPermission("Ventas", "AplicarDescuento")]
    [HttpGet("descuentos/maximo")]
    public async Task<IActionResult> GetDescuentoMaximo()
    {
        var result = await sender.Send(new GetConfiguracionVentaQuery());

        return result.IsSuccess ? Ok(result.Value!.DescuentoMaximo) : result.ToProblemResult();
    }

    [HasPermission("Ventas", "Leer")]
    [HttpGet("descuentos")]
    public async Task<IActionResult> GetReporteDescuentos([FromQuery] DateOnly desde, [FromQuery] DateOnly hasta)
    {
        var result = await sender.Send(new GetReporteDescuentosQuery(desde, hasta));

        return result.ToActionResult();
    }

    [HasPermission("Empresas", "Actualizar")]
    [HttpPut("descuentos/maximo")]
    public async Task<IActionResult> GuardarDescuentoMaximo([FromBody] GuardarDescuentoMaximoCommand command)
    {
        var result = await sender.Send(command);

        return result.ToActionResult();
    }

    [HasPermission("Ventas", "Crear")]
    [HttpGet("configuracion")]
    public async Task<IActionResult> GetConfiguracion()
    {
        var result = await sender.Send(new GetConfiguracionVentaQuery());

        return result.ToActionResult();
    }

    [HasPermission("Ventas", "Anular")]
    [HttpPut("{id:guid}/anular")]
    public async Task<IActionResult> Anular(Guid id, [FromBody] string motivo)
    {
        var result = await sender.Send(new AnularVentaCommand(id, motivo));

        return result.ToActionResult();
    }

    [HasPermission("Ventas", "Actualizar")]
    [HttpPut("{id:guid}/completar")]
    public async Task<IActionResult> Completar(Guid id, [FromBody] CompletarVentaBody body)
    {
        var result = await sender.Send(new CompletarVentaCommand(id, body.Pagos, body.Detalles, body.ClienteId, body.AseguradoraId, body.MontoCubiertoSeguro, body.RecetaVerificada, body.TipoComprobante, body.ClienteFactura));

        return result.ToActionResult();
    }

    [HasPermission("Ventas", "Actualizar")]
    [HttpPut("{id:guid}/detalles")]
    public async Task<IActionResult> ActualizarDetalles(Guid id, [FromBody] ActualizarVentaPendienteBody body)
    {
        var result = await sender.Send(new ActualizarVentaPendienteCommand(id, body.Detalles, body.ClienteId));

        return result.ToActionResult();
    }

    [HasPermission("Ventas", "Leer")]
    [HttpPost("exportar")]
    public async Task<IActionResult> Exportar([FromBody] VentaExportRequest request, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetVentasQuery
        {
            FechaInicio = request.FechaInicio,
            FechaFin = request.FechaFin,
            Estado = request.Estado,
            EmpleadoId = request.EmpleadoId,
            ClienteId = request.ClienteId,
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

        var rows = result.Value.Items.Select(v => new object?[]
        {
            v.CodigoVenta,
            v.FechaHora.ToPeruString(request.DateFormat),
            v.ClienteNombre,
            v.EmpleadoNombre,
            v.Total,
            v.Estado,
            v.ItemsCount,
        });

        var bytes = ExcelTemplateGenerator.GenerateReport(request.Headers, rows);
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "ventas.xlsx");
    }
}

public record VentaExportRequest(
    [ExportHeaders] string[] Headers,
    [ExportDateFormat] string DateFormat,
    DateTime? FechaInicio,
    DateTime? FechaFin,
    EstadoVenta? Estado,
    Guid? EmpleadoId,
    Guid? ClienteId);

public record CompletarVentaBody(
    List<CreateVentaPagoDto> Pagos,
    List<CreateVentaDetailDto>? Detalles,
    Guid? ClienteId,
    Guid? AseguradoraId,
    decimal? MontoCubiertoSeguro,
    bool RecetaVerificada = false,
    TipoComprobante? TipoComprobante = null,
    ClienteFacturaDto? ClienteFactura = null);

public record ActualizarVentaPendienteBody(
    List<CreateVentaDetailDto> Detalles,
    Guid? ClienteId);
