using SOFIA.Application.Common.Interfaces;

namespace SOFIA.Application.Proveedores.Commands.ActualizarPrecioProveedor;

public record ActualizarPrecioProveedorCommand(Guid Id, decimal CostoPorUnidadBase, int LeadTimeDias, int CantidadMinCompra) : ICommand<Guid>;
