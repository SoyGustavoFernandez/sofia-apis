namespace SOFIA.Application.Common.Interfaces;

// The module and action pairs the API actually enforces
public interface IPermissionCatalog
{
    bool Exists(string modulo, string accion);
}
