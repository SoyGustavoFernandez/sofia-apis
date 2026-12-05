using SOFIA.Domain.Common;

namespace SOFIA.Application.Sunat.Envios;

// Outcome of mapping one comprobante: the identity is always known, the payload only when the mapping succeeded
public sealed record SunatEnvioBorrador(string ExternalId, string DocumentType, string Series, int Number, string? Ruta, string? PayloadJson, Error? Error)
{
    public bool EsValido => Error is null && Ruta is not null && PayloadJson is not null;
}
