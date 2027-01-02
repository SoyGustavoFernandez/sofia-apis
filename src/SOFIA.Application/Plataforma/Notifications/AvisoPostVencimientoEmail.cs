using System.Globalization;
using System.Net;
using SOFIA.Application.Common.Models;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Plataforma.Notifications;

/// <summary>Mail sent once the access ended: at expiry, and before the data may be deleted.</summary>
public static class AvisoPostVencimientoEmail
{
    public static EmailMessage Build(
        string to, string empresa, EstadoEmpresa estado, DateTimeOffset vencimiento, DateOnly eliminacion, int diasParaEliminar, int hito, PlataformaConfiguracionPago? pago)
    {
        var plan = estado == EstadoEmpresa.TrialActivo ? "prueba" : "suscripción";
        var vencio = $"Tu {plan} de Kompila Farmacia venció el {Texto(AvisoEnviado.DiaEnPeru(vencimiento))} y ya no tienes acceso al sistema.";
        var esEliminacion = hito != AvisoEnviado.HitoVencida;

        List<string> parrafos = [$"Hola, {empresa}:", vencio];
        if (esEliminacion)
        {
            parrafos.Add($"A partir del {Texto(eliminacion)}, en {diasParaEliminar} días, podremos eliminar o anonimizar la información de tu empresa, salvo la que la ley obligue a conservar. Después no podrás recuperarla.");
        }
        else
        {
            parrafos.Add($"Conservamos tu información hasta el {Texto(eliminacion)}. Si reactivas antes de esa fecha, la recuperas tal como la dejaste.");
        }

        parrafos.Add(AvisoVencimientoEmail.ComoPagar(pago, "Para recuperar tu acceso y tu información"));
        if (!string.IsNullOrWhiteSpace(pago?.Instrucciones))
        {
            parrafos.Add(pago.Instrucciones);
        }

        // The company name comes from an anonymous form, so everything is encoded in the HTML part
        var html = string.Concat(parrafos.Select(p => $"<p>{WebUtility.HtmlEncode(p)}</p>"));
        var asunto = esEliminacion
            ? $"Tu información en Kompila Farmacia se podrá eliminar en {diasParaEliminar} días"
            : $"Tu {plan} de Kompila Farmacia venció";

        return new EmailMessage(to, asunto, html, string.Join("\n\n", parrafos));
    }

    private static string Texto(DateOnly fecha) => fecha.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
}
