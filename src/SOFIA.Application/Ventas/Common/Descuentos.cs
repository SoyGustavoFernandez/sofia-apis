using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Ventas.Commands.CreateVenta;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Ventas.Common;

public static class Descuentos
{
    public const string Modulo = "Ventas";
    public const string Accion = "AplicarDescuento";

    public static bool TieneDescuento(this CreateVentaDetailDto linea) =>
        linea.DescuentoPorcentaje is > 0 || linea.DescuentoMonto is > 0;

    public static async Task<bool> PuedeAplicarAsync(IApplicationDbContext context, ICurrentUser currentUser, CancellationToken cancellationToken)
    {
        if (currentUser.IsInRole(Rol.AdminRoleName))
        {
            return true;
        }

        var cuentaId = Guid.TryParse(currentUser.CuentaId, out var id) ? id : Guid.Empty;
        var rolIds = context.Cuentas.Where(c => c.Id == cuentaId).SelectMany(c => c.Roles).Select(r => r.Id);
        return await context.PermisosRol.AnyAsync(p => rolIds.Contains(p.RolId) && p.ModuloSistema == Modulo && p.Accion == Accion, cancellationToken);
    }

    // Only a request that actually discounts needs the permission
    public static async Task<Result> ValidarPermisoAsync(
        IApplicationDbContext context, ICurrentUser currentUser, IReadOnlyCollection<CreateVentaDetailDto>? lineas, CancellationToken cancellationToken) =>
        lineas?.Any(TieneDescuento) != true || await PuedeAplicarAsync(context, currentUser, cancellationToken)
            ? Result.Success()
            : Result.Failure(Error.Forbidden("Venta.Descuento.NoPermitido", "You are not allowed to apply discounts."), 403);

    public static async Task<decimal> MaximoAsync(IApplicationDbContext context, Guid sucursalId, CancellationToken cancellationToken) =>
        await context.Sucursales
            .Where(s => s.Id == sucursalId)
            .Join(context.Empresas, s => s.EmpresaId, e => (Guid?)e.Id, (s, e) => (decimal?)e.DescuentoMaximoPorcentaje)
            .FirstOrDefaultAsync(cancellationToken) ?? Empresa.DescuentoMaximoPorDefecto;

    // The charged unit price is kept to the cent, so the sale, its document and its returns all agree
    public static Result<decimal> PrecioNeto(CreateVentaDetailDto linea, decimal precioLista, decimal cantidadBase, decimal maximo)
    {
        if (!linea.TieneDescuento())
        {
            return Result.Success(precioLista);
        }

        if (string.IsNullOrWhiteSpace(linea.DescuentoMotivo))
        {
            return Fallo("Venta.Descuento.SinMotivo", "A discount needs a reason.");
        }

        var bruto = precioLista * cantidadBase;
        var monto = linea.DescuentoMonto ?? (bruto * linea.DescuentoPorcentaje!.Value / 100m);
        if (bruto <= 0 || monto > bruto * maximo / 100m)
        {
            return Fallo("Venta.Descuento.SobreElTope", "The discount exceeds the company limit.");
        }

        var neto = Math.Round((bruto - monto) / cantidadBase, 2, MidpointRounding.AwayFromZero);
        return neto > 0 ? Result.Success(neto) : Fallo("Venta.Descuento.SobreElTope", "A line cannot be given away.");
    }

    private static Result<decimal> Fallo(string codigo, string mensaje) => Result.Failure<decimal>(Error.Validation(codigo, mensaje));
}
