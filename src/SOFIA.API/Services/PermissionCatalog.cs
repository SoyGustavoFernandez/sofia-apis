using System.Reflection;
using SOFIA.Application.Common.Interfaces;

namespace SOFIA.API.Services;

public sealed class PermissionCatalog : IPermissionCatalog
{
    // Read from the controller attributes so the catalog can never drift from what is enforced
    public static readonly IReadOnlyList<(string Module, string Action)> Pairs = [.. Assembly.GetExecutingAssembly()
        .GetTypes()
        .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract)
        .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .SelectMany(m => m.GetCustomAttributes<HasPermissionAttribute>().Select(a => (a.Module, a.Action))
                .Concat(m.GetCustomAttributes<HasPermissionOrPlataformaAttribute>().Select(a => (a.Module, a.Action)))))
        .Distinct()];

    public IReadOnlyList<(string Module, string Action)> All => Pairs;

    public bool Exists(string modulo, string accion) => Pairs.Contains((modulo, accion));
}
