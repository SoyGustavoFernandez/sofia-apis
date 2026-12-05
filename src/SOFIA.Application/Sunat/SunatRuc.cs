namespace SOFIA.Application.Sunat;

// RUC rules of SUNAT: 11 digits whose last one is the modulus 11 check digit of the first ten
public static class SunatRuc
{
    private static readonly int[] Pesos = [5, 4, 3, 2, 7, 6, 5, 4, 3, 2];

    public static bool EsValido(string? ruc)
    {
        if (ruc is not { Length: 11 } || !ruc.All(char.IsAsciiDigit))
        {
            return false;
        }

        var suma = 0;
        for (var i = 0; i < Pesos.Length; i++)
        {
            suma += (ruc[i] - '0') * Pesos[i];
        }

        var digito = 11 - (suma % 11);
        var esperado = digito switch
        {
            10 => 0,
            11 => 1,
            _ => digito
        };

        return ruc[10] - '0' == esperado;
    }
}
