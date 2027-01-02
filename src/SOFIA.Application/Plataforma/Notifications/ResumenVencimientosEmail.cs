using System.Globalization;
using System.Net;
using SOFIA.Application.Common.Models;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Plataforma.Notifications;

public static class ResumenVencimientosEmail
{
    // Without an admin email the company gets no notice at all, so the owner has to reach it some other way
    private const string SinCorreo = "SIN CORREO, avísale por otro medio";

    public static EmailMessage Build(string to, IReadOnlyList<EmpresaPorVencerResumen> porVencer, IReadOnlyList<EmpresaPorEliminarResumen> porEliminar)
    {
        List<(string Titulo, List<string> Lineas)> secciones = [];
        List<string> asunto = [];
        if (porVencer.Count > 0)
        {
            secciones.Add(($"Empresas que vencen en los próximos {AvisoEnviado.DiasPrimerAviso} días: {porVencer.Count}", [.. porVencer.Select(LineaPorVencer)]));
            asunto.Add($"{porVencer.Count} empresas por vencer");
        }

        if (porEliminar.Count > 0)
        {
            secciones.Add(($"Empresas cuya información se podrá eliminar en los próximos {AvisoEnviado.DiasPrimerAvisoEliminacion} días: {porEliminar.Count}", [.. porEliminar.Select(LineaPorEliminar)]));
            asunto.Add($"{porEliminar.Count} por eliminar");
        }

        var html = string.Concat(secciones.Select(s =>
            $"<p>{WebUtility.HtmlEncode(s.Titulo)}</p><ul>{string.Concat(s.Lineas.Select(l => $"<li>{WebUtility.HtmlEncode(l)}</li>"))}</ul>"));
        var texto = string.Join("\n\n", secciones.Select(s => $"{s.Titulo}\n\n{string.Join('\n', s.Lineas)}"));

        return new EmailMessage(to, $"Kompila Farmacia: {string.Join(", ", asunto)}", html, texto);
    }

    private static string LineaPorVencer(EmpresaPorVencerResumen e)
    {
        var plan = e.Estado == EstadoEmpresa.TrialActivo ? "prueba" : "suscripción";
        return $"{e.Nombre} (RUC {e.Ruc}) - {plan} - vence el {Texto(AvisoEnviado.DiaEnPeru(e.Vencimiento))}, faltan {e.DiasRestantes} días - {Correos(e.Correos)}";
    }

    private static string LineaPorEliminar(EmpresaPorEliminarResumen e) =>
        $"{e.Nombre} (RUC {e.Ruc}) - desde el {Texto(e.Eliminacion)}, faltan {e.DiasRestantes} días - {Correos(e.Correos)}";

    private static string Correos(string correos) => string.IsNullOrWhiteSpace(correos) ? SinCorreo : correos;

    private static string Texto(DateOnly fecha) => fecha.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
}
