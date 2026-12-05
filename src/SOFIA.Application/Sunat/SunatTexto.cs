using System.Text;

namespace SOFIA.Application.Sunat;

// The billing API only takes single line texts, each with its own maximum and sometimes a minimum
public static class SunatTexto
{
    // Breaks, tabs, controls and broken characters become spaces, the fallback replaces a blank value
    public static string Linea(string? valor, int maximo, string porDefecto = "", int minimo = 0)
    {
        var limpio = new StringBuilder();
        foreach (var rune in (valor ?? string.Empty).EnumerateRunes())
        {
            _ = Rune.IsControl(rune) || rune.Value is 0x2028 or 0x2029 or 0xFFFD or 0xFFFE or 0xFFFF
                ? limpio.Append(' ')
                : limpio.Append(rune.ToString());
        }

        var texto = limpio.ToString().Trim();
        if (texto.Length == 0)
        {
            texto = porDefecto;
        }

        if (texto.Length > maximo)
        {
            // Never cut a surrogate pair in half
            texto = texto[..(char.IsHighSurrogate(texto[maximo - 1]) ? maximo - 1 : maximo)].TrimEnd();
        }

        // A blank value without fallback stays blank, so the API refuses it instead of billing a made up one
        return texto.Length == 0 ? texto : texto.PadRight(minimo, '.');
    }
}
