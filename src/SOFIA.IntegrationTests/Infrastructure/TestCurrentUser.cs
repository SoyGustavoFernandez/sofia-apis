using SOFIA.Application.Common.Interfaces;

namespace SOFIA.IntegrationTests.Infrastructure;

/// <summary>
/// Replaces the HTTP-based current user so tests run inside a known tenant and can switch it.
/// </summary>
public sealed class TestCurrentUser : ICurrentUser
{
    public static readonly Guid DefaultEmpresaId = Guid.Parse("6f1b2c3d-0000-4000-8000-000000000001");

    public Guid? Empresa { get; set; } = DefaultEmpresaId;

    public Guid? Empleado { get; set; }

    public Guid? Sucursal { get; set; }

    public bool Admin { get; set; }

    public Guid? Cuenta { get; set; }

    public string? Id => Empleado?.ToString();
    public string? CuentaId => Cuenta?.ToString();
    public string? Name => "integration-test";
    public string? SucursalId => Sucursal?.ToString();
    public string? EmpresaId => Empresa?.ToString();
    public bool IsAuthenticated => Empresa is not null;
    public bool EsAdminPlataforma { get; set; }
    public string? ClientIpAddress => "127.0.0.1";
    public bool IsInRole(string roleName) => Admin && roleName == "Admin";
}
