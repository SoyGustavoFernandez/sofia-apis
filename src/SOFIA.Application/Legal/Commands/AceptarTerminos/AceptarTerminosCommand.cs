using SOFIA.Application.Common.Interfaces;

namespace SOFIA.Application.Legal.Commands.AceptarTerminos;

public record AceptarTerminosCommand(string Version) : ICommand<Guid>;
