using SOFIA.Application.Common.Interfaces;

namespace SOFIA.Application.Sunat.Commands.RecibirWebhookSunat;

// Raw body as received, the signature is verified over these exact bytes
public record RecibirWebhookSunatCommand(Guid EmpresaId, string? FirmaWebhook, byte[] Cuerpo) : ICommand;
