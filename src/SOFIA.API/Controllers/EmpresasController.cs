using Microsoft.AspNetCore.RateLimiting;
using SOFIA.Application.Empresas.Commands.ActivarSuscripcionEmpresa;
using SOFIA.Application.Empresas.Commands.AgregarLecturasIa;
using SOFIA.Application.Empresas.Commands.AjustarLimitesEmpresa;
using SOFIA.Application.Empresas.Commands.CancelarEmpresa;
using SOFIA.Application.Empresas.Commands.ExtenderPruebaEmpresa;
using SOFIA.Application.Empresas.Commands.RegistrarEmpresa;
using SOFIA.Application.Empresas.Commands.SuspenderEmpresa;
using SOFIA.Application.Empresas.Commands.UpdateEmpresa;
using SOFIA.Application.Empresas.Queries.GetEmpresaById;
using SOFIA.Application.Empresas.Queries.GetEmpresas;
using SOFIA.Application.Security;
using SOFIA.Application.Sunat.Commands.GuardarConfiguracionSunat;
using SOFIA.Application.Sunat.Queries.GetConfiguracionSunat;
using SOFIA.Domain.Entities;
using SOFIA.Infrastructure.Excel;

namespace SOFIA.API.Controllers;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/[controller]")]
public class EmpresasController(ISender sender) : ControllerBase
{
    /// <summary>
    /// Public registration: creates the company, main branch, admin user, and returns a JWT for immediate login.
    /// </summary>
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingExtensions.SignUpPolicy)]
    [HttpPost("registrar")]
    public async Task<IActionResult> Registrar([FromBody] RegistrarEmpresaCommand command)
    {
        var result = await sender.Send(command);
        if (!result.IsSuccess)
        {
            return result.ToProblemResult();
        }

        Response.AppendRefreshTokenCookie(result.Value.RefreshToken, result.Value.RefreshTokenExpiry);
        return StatusCode(201, new { token = result.Value.AccessToken });
    }

    [HasPermissionOrPlataforma("Empresas", "Leer")]
    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] string? nombre,
        [FromQuery] EstadoEmpresa? estado,
        [FromQuery] DateTimeOffset? fechaVencimientoDesde,
        [FromQuery] DateTimeOffset? fechaVencimientoHasta,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 25)
    {
        var result = await sender.Send(new GetEmpresasQuery
        {
            Nombre = nombre,
            Estado = estado,
            FechaVencimientoDesde = fechaVencimientoDesde,
            FechaVencimientoHasta = fechaVencimientoHasta,
            PageNumber = pageNumber,
            PageSize = pageSize
        });
        return result.ToActionResult();
    }

    [HasPermissionOrPlataforma("Empresas", "Leer")]
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById(Guid id)
    {
        var result = await sender.Send(new GetEmpresaByIdQuery(id));
        return result.ToActionResult();
    }

    [HasPermission("Empresas", "Actualizar")]
    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateEmpresaCommand command)
    {
        command = command with { Id = id };
        var result = await sender.Send(command);
        return result.ToActionResult();
    }

    [Authorize(Policy = PlataformaAdminPolicy.Name)]
    [HttpPut("{id:guid}/suscripcion/activar")]
    public async Task<IActionResult> ActivarSuscripcion(Guid id, [FromBody] ActivarSuscripcionRequest request)
    {
        var result = await sender.Send(new ActivarSuscripcionEmpresaCommand
        {
            Id = id,
            FechaVencimiento = request.FechaVencimiento,
            Plan = request.Plan,
            LimiteSucursales = request.LimiteSucursales,
            LimiteUsuarios = request.LimiteUsuarios,
            LimiteLecturasIa = request.LimiteLecturasIa
        });
        return result.ToActionResult();
    }

    [Authorize(Policy = PlataformaAdminPolicy.Name)]
    [HttpPut("{id:guid}/suscripcion/limites")]
    public async Task<IActionResult> AjustarLimites(Guid id, [FromBody] LimitesRequest request)
    {
        var result = await sender.Send(new AjustarLimitesEmpresaCommand
        {
            Id = id,
            LimiteSucursales = request.LimiteSucursales,
            LimiteUsuarios = request.LimiteUsuarios,
            LimiteLecturasIa = request.LimiteLecturasIa
        });
        return result.ToActionResult();
    }

    [Authorize(Policy = PlataformaAdminPolicy.Name)]
    [HttpPost("{id:guid}/suscripcion/lecturas-ia")]
    public async Task<IActionResult> AgregarLecturasIa(Guid id, [FromBody] PaquetesRequest request)
    {
        var result = await sender.Send(new AgregarLecturasIaCommand { Id = id, Paquetes = request.Paquetes });
        return result.ToActionResult();
    }

    [Authorize(Policy = PlataformaAdminPolicy.Name)]
    [HttpPut("{id:guid}/suscripcion/extender-prueba")]
    public async Task<IActionResult> ExtenderPrueba(Guid id, [FromBody] SuscripcionFechaRequest request)
    {
        var result = await sender.Send(new ExtenderPruebaEmpresaCommand { Id = id, FechaVencimiento = request.FechaVencimiento });
        return result.ToActionResult();
    }

    [Authorize(Policy = PlataformaAdminPolicy.Name)]
    [HttpPut("{id:guid}/suscripcion/suspender")]
    public async Task<IActionResult> Suspender(Guid id)
    {
        var result = await sender.Send(new SuspenderEmpresaCommand(id));
        return result.ToActionResult();
    }

    [Authorize(Policy = PlataformaAdminPolicy.Name)]
    [HttpPut("{id:guid}/suscripcion/cancelar")]
    public async Task<IActionResult> Cancelar(Guid id)
    {
        var result = await sender.Send(new CancelarEmpresaCommand(id));
        return result.ToActionResult();
    }

    // Never returns the secrets, only whether each one is stored
    [Authorize(Policy = PlataformaAdminPolicy.Name)]
    [HttpGet("{id:guid}/facturacion-sunat")]
    public async Task<IActionResult> GetFacturacionSunat(Guid id, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetConfiguracionSunatQuery(id), cancellationToken);
        return result.ToActionResult();
    }

    [Authorize(Policy = PlataformaAdminPolicy.Name)]
    [HttpPut("{id:guid}/facturacion-sunat")]
    public async Task<IActionResult> GuardarFacturacionSunat(Guid id, [FromBody] FacturacionSunatRequest request, CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new GuardarConfiguracionSunatCommand(id, request.ApiKey, request.WebhookSecret, request.Habilitado, request.DesdeUtc), cancellationToken);
        return result.ToActionResult();
    }

    [HasPermissionOrPlataforma("Empresas", "Leer")]
    [HttpPost("exportar")]
    public async Task<IActionResult> Exportar([FromBody] EmpresaExportRequest request, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetEmpresasQuery
        {
            Nombre = request.Nombre,
            Estado = request.Estado,
            FechaVencimientoDesde = request.FechaVencimientoDesde,
            FechaVencimientoHasta = request.FechaVencimientoHasta,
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
            e.Nombre,
            e.RUC,
            e.Estado.ToString(),
            e.EstaVigente ? request.YesLabel : request.NoLabel,
            e.FechaInicioTrial.ToString("dd/MM/yyyy"),
            e.FechaVencimiento.ToString("dd/MM/yyyy"),
            e.CantidadSucursales,
        });

        var bytes = ExcelTemplateGenerator.GenerateReport(request.Headers, rows);
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "empresas.xlsx");
    }

    public record SuscripcionFechaRequest(DateTimeOffset FechaVencimiento);

    public record ActivarSuscripcionRequest(
        DateTimeOffset FechaVencimiento, PlanSuscripcion? Plan, int? LimiteSucursales, int? LimiteUsuarios, int? LimiteLecturasIa);

    public record LimitesRequest(int? LimiteSucursales, int? LimiteUsuarios, int? LimiteLecturasIa);

    public record PaquetesRequest(int Paquetes);

    public record FacturacionSunatRequest(string? ApiKey, string? WebhookSecret, bool Habilitado, DateTime DesdeUtc);

    public record EmpresaExportRequest([ExportHeaders] string[] Headers, [ExportLabel] string YesLabel, [ExportLabel] string NoLabel, string? Nombre, EstadoEmpresa? Estado, DateTimeOffset? FechaVencimientoDesde, DateTimeOffset? FechaVencimientoHasta);
}
