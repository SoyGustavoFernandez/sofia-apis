namespace SOFIA.Domain.Enums;

// PDF formats of the billing API, stored as text per branch
public static class FormatoImpresion
{
    public const string A4 = "a4";
    public const string Ticket80 = "ticket80";
    public const string Ticket58 = "ticket58";

    public static bool EsValido(string? formato) => formato is A4 or Ticket80 or Ticket58;
}
