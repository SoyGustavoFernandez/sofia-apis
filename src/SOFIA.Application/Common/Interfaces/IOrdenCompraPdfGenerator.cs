namespace SOFIA.Application.Common.Interfaces;

// The order sent to the supplier; it deliberately carries no prices
public record OrdenCompraPdfLinea(string Producto, string Unidad, decimal Cantidad);

public record OrdenCompraPdf(
    string Numero, DateTimeOffset Fecha, DateOnly? FechaEntregaEsperada,
    string Empresa, string? Ruc, string Sucursal, string Direccion,
    string Proveedor, string ProveedorRuc, string? Notas, IReadOnlyList<OrdenCompraPdfLinea> Lineas,
    bool EsDevolucion = false);

public interface IOrdenCompraPdfGenerator
{
    byte[] Generar(OrdenCompraPdf orden);
}
