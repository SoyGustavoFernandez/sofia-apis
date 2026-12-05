using SOFIA.Application.Common.Interfaces;
using SOFIA.Domain.Enums;

namespace SOFIA.Application.CatalogoServicios.Commands.UpdateServicioCatalogo;

public record UpdateServicioCatalogoCommand(Guid Id, string Nombre, decimal Precio, bool AplicaMedicamento = false, bool RegistraResultado = false, AfectacionIgv? AfectacionIgv = null) : ICommand;
