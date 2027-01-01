namespace SOFIA.Application.Ventas.Queries.GetConfiguracionVenta;

public record ConfiguracionVentaDto(bool ExigirRegistroReceta, bool PuedeDescontar = false, decimal DescuentoMaximo = 0);
