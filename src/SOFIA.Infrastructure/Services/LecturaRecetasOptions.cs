namespace SOFIA.Infrastructure.Services;

public class LecturaRecetasOptions
{
    public const string SectionName = "LecturaRecetas";

    // Off unless it is turned on explicitly: the photo carries patient data and goes to an external provider
    public bool Habilitada { get; init; }
}
