namespace SOFIA.Application.Common.Interfaces;

// The module and action pairs the API actually enforces
public interface IPermissionCatalog
{
    IReadOnlyList<(string Module, string Action)> All { get; }

    bool Exists(string modulo, string accion);
}
