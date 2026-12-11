namespace SOFIA.Domain.Enums;

// Stored as text in Estado_Aceptacion (VARCHAR(20)); Aceptado, Rechazado and Anulado are set by SunatEnvioProcessor from the billing API response
public static class EstadoComprobanteSunat
{
    public const string NoEnviado = "NoEnviado";
    public const string Aceptado = "Aceptado";
    public const string Rechazado = "Rechazado";
    public const string Anulado = "Anulado";
}
