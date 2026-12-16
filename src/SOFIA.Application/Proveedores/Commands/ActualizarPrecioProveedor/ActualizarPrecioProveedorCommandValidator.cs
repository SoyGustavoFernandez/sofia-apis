using FluentValidation;
using SOFIA.Application.Proveedores.Commands.RegistrarPrecioProveedor;

namespace SOFIA.Application.Proveedores.Commands.ActualizarPrecioProveedor;

public class ActualizarPrecioProveedorCommandValidator : AbstractValidator<ActualizarPrecioProveedorCommand>
{
    public ActualizarPrecioProveedorCommandValidator()
    {
        _ = RuleFor(v => v.Id).NotEmpty();
        _ = RuleFor(v => v.CostoPorUnidadBase).GreaterThanOrEqualTo(0).LessThanOrEqualTo(RegistrarPrecioProveedorCommandValidator.PrecioCompraMaximo);
        _ = RuleFor(v => v.LeadTimeDias).GreaterThanOrEqualTo(0).WithErrorCode("PrecioProveedor.LeadTimeDias.Invalido");
        _ = RuleFor(v => v.CantidadMinCompra).GreaterThanOrEqualTo(1).WithErrorCode("PrecioProveedor.CantidadMinCompra.Invalido");
    }
}
