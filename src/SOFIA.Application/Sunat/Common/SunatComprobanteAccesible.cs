using SOFIA.Domain.Entities;

namespace SOFIA.Application.Sunat.Common;

// Comprobante reachable by the caller: the tenant filter scopes the company and the sale's branch must be the caller's one
public sealed record SunatComprobanteAccesible(SunatComprobanteEmitido Comprobante, Guid SucursalId, string FormatoImpresion, SunatEnvio? Envio);
