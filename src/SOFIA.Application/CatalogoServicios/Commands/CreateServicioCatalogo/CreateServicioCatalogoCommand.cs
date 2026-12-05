using SOFIA.Application.Common.Interfaces;
using SOFIA.Domain.Enums;

namespace SOFIA.Application.CatalogoServicios.Commands.CreateServicioCatalogo;

public record CreateServicioCatalogoCommand(string Nombre, decimal Precio, bool AplicaMedicamento = false, bool RegistraResultado = false, AfectacionIgv? AfectacionIgv = null) : ICommand<Guid>;
