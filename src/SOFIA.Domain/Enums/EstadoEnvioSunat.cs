namespace SOFIA.Domain.Enums;

// Delivery state of a comprobante towards the billing API, Observado means accepted with SUNAT notes
public enum EstadoEnvioSunat
{
    Pendiente,
    EnProceso,
    Aceptado,
    Observado,
    Rechazado,
    Fallido,
    BajaEnCurso,
    DadoDeBaja
}
