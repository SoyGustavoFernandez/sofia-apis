using SOFIA.Application.Common.Interfaces;
using SOFIA.Domain.Enums;

namespace SOFIA.Application.Onboarding.Commands.RegistrarProductoSinStock;

// Makes a product sellable at the user's branch without loading any inventory; returns the product id
public record RegistrarProductoSinStockCommand(
    string CodigoNacional,
    string NombreComercial,
    string LaboratorioNombre,
    Guid UnidadBaseId,
    CondicionVenta CondicionVenta,
    decimal PrecioVentaBase) : ICommand<Guid>;
