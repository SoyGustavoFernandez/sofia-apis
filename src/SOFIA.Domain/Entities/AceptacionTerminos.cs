using SOFIA.Domain.Common;

namespace SOFIA.Domain.Entities;

// Evidence that a company accepted one version of the terms and privacy policy; never edited
public sealed class AceptacionTerminos : BaseEntity
{
    public const int MaxVersionLength = 20;
    public const int MaxUsuarioLength = 50;
    public const int MaxDireccionIpLength = 45;

    private AceptacionTerminos() { }

    public Guid CuentaId { get; private set; }
    public string Usuario { get; private set; } = string.Empty;
    public string Version { get; private set; } = string.Empty;
    public DateTimeOffset AceptadoEn { get; private set; }
    public string? DireccionIp { get; private set; }

    public static AceptacionTerminos Create(Guid empresaId, Guid cuentaId, string usuario, string version, string? direccionIp) => new()
    {
        TenantId = empresaId,
        CuentaId = cuentaId,
        Usuario = usuario.Length > MaxUsuarioLength ? usuario[..MaxUsuarioLength] : usuario,
        Version = version,
        AceptadoEn = DateTimeOffset.UtcNow,
        DireccionIp = direccionIp is { Length: > MaxDireccionIpLength } ? direccionIp[..MaxDireccionIpLength] : direccionIp,
    };
}
