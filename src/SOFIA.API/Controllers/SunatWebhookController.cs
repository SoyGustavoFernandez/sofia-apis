using Microsoft.AspNetCore.RateLimiting;
using SOFIA.Application.Sunat;
using SOFIA.Application.Sunat.Commands.RecibirWebhookSunat;

namespace SOFIA.API.Controllers;

// Each company registers its own URL in the billing API, the HMAC signature proves the origin
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/webhooks/sunat")]
public class SunatWebhookController(ISender sender) : ControllerBase
{
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingExtensions.SunatWebhookPolicy)]
    [RequestSizeLimit(RecibirWebhookSunatCommandValidator.CuerpoMaximo)]
    [HttpPost("{empresaId:guid}")]
    public async Task<IActionResult> Recibir(Guid empresaId, CancellationToken cancellationToken)
    {
        // Raw bytes: the signature covers the body exactly as sent, so it is never model-bound
        var cuerpo = await LeerCuerpoAsync(cancellationToken);
        if (cuerpo is null)
        {
            return StatusCode(StatusCodes.Status413PayloadTooLarge);
        }

        var firma = Request.Headers[SunatWebhookFirma.Header].ToString();
        var result = await sender.Send(new RecibirWebhookSunatCommand(empresaId, firma, cuerpo), cancellationToken);

        return result.IsSuccess ? Ok() : result.ToProblemResult();
    }

    // Null when the body goes past the limit, also without a Content-Length header
    private async Task<byte[]?> LeerCuerpoAsync(CancellationToken cancellationToken)
    {
        using var memoria = new MemoryStream();
        var buffer = new byte[8192];
        int leidos;
        while ((leidos = await Request.Body.ReadAsync(buffer, cancellationToken)) > 0)
        {
            if (memoria.Length + leidos > RecibirWebhookSunatCommandValidator.CuerpoMaximo)
            {
                return null;
            }

            await memoria.WriteAsync(buffer.AsMemory(0, leidos), cancellationToken);
        }

        return memoria.ToArray();
    }
}
