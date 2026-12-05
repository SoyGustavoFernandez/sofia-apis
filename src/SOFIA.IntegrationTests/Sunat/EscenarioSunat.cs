namespace SOFIA.IntegrationTests.Sunat;

// A registered company with one branch ready to bill, its admin signed in and its billing credentials
public sealed record EscenarioSunat(
    Guid EmpresaId,
    Guid SucursalId,
    Guid EmpleadoId,
    Guid SesionId,
    string Usuario,
    string ApiKey,
    string WebhookSecret,
    HttpClient Http);
