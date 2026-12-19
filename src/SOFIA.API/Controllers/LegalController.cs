using Microsoft.AspNetCore.RateLimiting;
using SOFIA.Application.Legal.Commands.AceptarTerminos;
using SOFIA.Application.Legal.Commands.GuardarDatosTitular;
using SOFIA.Application.Legal.Queries.GetDatosTitular;
using SOFIA.Application.Legal.Queries.GetEstadoTerminos;
using SOFIA.Application.Security;

namespace SOFIA.API.Controllers;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/[controller]")]
public class LegalController(ISender sender) : ControllerBase
{
    /// <summary>Who operates the platform, shown on the public terms and privacy pages.</summary>
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingExtensions.PublicInfoPolicy)]
    [HttpGet("titular")]
    public async Task<IActionResult> GetDatosTitular(CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetDatosTitularQuery(), cancellationToken);
        return result.ToActionResult();
    }

    [Authorize(Policy = PlataformaAdminPolicy.Name)]
    [HttpPut("titular")]
    public async Task<IActionResult> GuardarDatosTitular([FromBody] GuardarDatosTitularCommand command, CancellationToken cancellationToken)
    {
        var result = await sender.Send(command, cancellationToken);
        return result.IsSuccess ? NoContent() : result.ToProblemResult();
    }

    [Authorize]
    [HttpGet("terminos/estado")]
    public async Task<IActionResult> GetEstadoTerminos(CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetEstadoTerminosQuery(), cancellationToken);
        return result.ToActionResult();
    }

    [Authorize]
    [HttpPost("terminos/aceptar")]
    public async Task<IActionResult> AceptarTerminos([FromBody] AceptarTerminosCommand command, CancellationToken cancellationToken)
    {
        var result = await sender.Send(command, cancellationToken);
        return result.IsSuccess ? NoContent() : result.ToProblemResult();
    }
}
