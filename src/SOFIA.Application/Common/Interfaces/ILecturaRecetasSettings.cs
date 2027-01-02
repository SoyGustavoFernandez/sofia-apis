using SOFIA.Domain.Common;

namespace SOFIA.Application.Common.Interfaces;

// Platform-wide switch of the AI prescription reading; while off, no company can use it even if it had turned it on
public interface ILecturaRecetasSettings
{
    bool Habilitada { get; }

    static readonly Error NoDisponible =
        Error.Conflict("Receta.AnalisisIa.NoDisponible", "AI prescription reading is not available.");
}
