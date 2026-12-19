using System.Text.RegularExpressions;
using SOFIA.Domain.Common;

namespace SOFIA.Domain.Entities;

/// <summary>Single row identifying who operates the platform, as published in the terms and privacy pages.</summary>
public sealed partial class PlataformaDatosTitular : BaseEntity
{
    public const int MaxRazonSocialLength = 200;
    public const int MaxDomicilioLength = 300;
    public const int MaxCorreoLength = 254;

    private PlataformaDatosTitular() { }

    public string RazonSocial { get; private set; } = string.Empty;
    public string? Ruc { get; private set; }
    public string Domicilio { get; private set; } = string.Empty;
    public string Correo { get; private set; } = string.Empty;
    public string Telefono { get; private set; } = string.Empty;

    public static Result<PlataformaDatosTitular> Create(string razonSocial, string? ruc, string domicilio, string correo, string telefono)
    {
        var datos = new PlataformaDatosTitular();
        var result = datos.Update(razonSocial, ruc, domicilio, correo, telefono);
        return result.IsFailure ? Result.Failure<PlataformaDatosTitular>(result.Error) : Result.Success(datos);
    }

    public Result Update(string razonSocial, string? ruc, string domicilio, string correo, string telefono)
    {
        if (string.IsNullOrWhiteSpace(razonSocial) || razonSocial.Trim().Length > MaxRazonSocialLength)
        {
            return Invalido("RazonSocial", "The legal name is required.");
        }

        var rucLimpio = string.IsNullOrWhiteSpace(ruc) ? null : ruc.Trim();
        if (rucLimpio is not null && !RucRegex().IsMatch(rucLimpio))
        {
            return Invalido("Ruc", "RUC must be exactly 11 digits.");
        }

        if (string.IsNullOrWhiteSpace(domicilio) || domicilio.Trim().Length > MaxDomicilioLength)
        {
            return Invalido("Domicilio", "The address is required.");
        }

        if (string.IsNullOrWhiteSpace(correo) || correo.Trim().Length > MaxCorreoLength || !correo.Contains('@'))
        {
            return Invalido("Correo", "A contact email is required.");
        }

        if (string.IsNullOrWhiteSpace(telefono) || !TelefonoRegex().IsMatch(telefono))
        {
            return Invalido("Telefono", "Phone must be 8 to 15 digits including the country code.");
        }

        RazonSocial = razonSocial.Trim();
        Ruc = rucLimpio;
        Domicilio = domicilio.Trim();
        Correo = correo.Trim();
        Telefono = telefono;
        return Result.Success();
    }

    private static Result Invalido(string campo, string mensaje) =>
        Result.Failure(Error.Validation($"DatosTitular.{campo}", mensaje));

    [GeneratedRegex("^[0-9]{11}$")]
    private static partial Regex RucRegex();

    [GeneratedRegex("^[0-9]{8,15}$")]
    private static partial Regex TelefonoRegex();
}
