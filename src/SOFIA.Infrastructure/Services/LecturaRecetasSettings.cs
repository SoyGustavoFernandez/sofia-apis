using Microsoft.Extensions.Options;
using SOFIA.Application.Common.Interfaces;

namespace SOFIA.Infrastructure.Services;

public class LecturaRecetasSettings(IOptions<LecturaRecetasOptions> options) : ILecturaRecetasSettings
{
    public bool Habilitada => options.Value.Habilitada;
}
