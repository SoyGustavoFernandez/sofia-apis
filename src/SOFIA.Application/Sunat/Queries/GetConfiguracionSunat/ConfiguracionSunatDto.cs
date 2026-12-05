namespace SOFIA.Application.Sunat.Queries.GetConfiguracionSunat;

// Only tells whether each secret is stored, never its value nor its encrypted form
public record ConfiguracionSunatDto(
    Guid EmpresaId,
    bool Configurada,
    bool Habilitado,
    DateTime? DesdeUtc,
    bool TieneApiKey,
    bool TieneWebhookSecret,
    bool IntegracionDisponible,
    string RutaWebhook);
