using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Behaviors;
using SOFIA.Application.Common.Extensions;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;

namespace SOFIA.Application.CuentasPorPagar;

public record RegistrarPagoProveedorCommand(Guid CuentaId, decimal Monto, DateOnly Fecha, MetodoPago Metodo, string? Referencia) : ICommand<Guid>, IProtegeReservaStock;

public record AnularPagoProveedorCommand(Guid CuentaId, Guid PagoId) : ICommand, IProtegeReservaStock;

public class RegistrarPagoProveedorValidator : AbstractValidator<RegistrarPagoProveedorCommand>
{
    public RegistrarPagoProveedorValidator()
    {
        _ = RuleFor(v => v.CuentaId).NotEmpty();
        _ = RuleFor(v => v.Monto).GreaterThan(0).PrecisionScale(12, 2, true);
        _ = RuleFor(v => v.Fecha).NotEmpty().Must(f => f <= FechaLocal.Hoy()).WithErrorCode("CuentaPorPagar.Pago.FechaFutura");
        _ = RuleFor(v => v.Metodo).IsInEnum();
        _ = RuleFor(v => v.Referencia).MaximumLength(PagoProveedor.ReferenciaMaxLength);
    }
}

internal static class CuentaPorPagarCarga
{
    public static async Task<Result<CuentaPorPagar>> CargarAsync(
        IApplicationDbContext context, ISucursalAccess sucursalAccess, Guid id, CancellationToken cancellationToken)
    {
        var cuenta = await context.CuentasPorPagar.AsTracking().Include(c => c.Pagos).FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        return cuenta is null || !await sucursalAccess.CanAccessAsync(cuenta.SucursalId, cancellationToken)
            ? Result.Failure<CuentaPorPagar>(Error.NotFound("CuentaPorPagar.NotFound", "The payable does not exist."), 404)
            : Result.Success(cuenta);
    }
}

public class RegistrarPagoProveedorHandler(IApplicationDbContext context, ISucursalAccess sucursalAccess, ICurrentUser currentUser)
    : IRequestHandler<RegistrarPagoProveedorCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(RegistrarPagoProveedorCommand request, CancellationToken cancellationToken)
    {
        var empleado = currentUser.GetEmpleadoId();
        if (empleado.IsFailure)
        {
            return Result.Failure<Guid>(empleado.Error, 403);
        }

        var cuenta = await CuentaPorPagarCarga.CargarAsync(context, sucursalAccess, request.CuentaId, cancellationToken);
        if (cuenta.IsFailure)
        {
            return Result.Failure<Guid>(cuenta.Error, cuenta.StatusCode);
        }

        var pago = cuenta.Value!.Pagar(request.Monto, request.Fecha, request.Metodo, request.Referencia, empleado.Value);
        if (pago.IsFailure)
        {
            return Result.Failure<Guid>(pago.Error);
        }

        _ = context.PagosProveedor.Add(pago.Value!);
        _ = await context.SaveChangesAsync(cancellationToken);
        return Result.Success(pago.Value!.Id, 201);
    }
}

public class AnularPagoProveedorHandler(IApplicationDbContext context, ISucursalAccess sucursalAccess, ICurrentUser currentUser)
    : IRequestHandler<AnularPagoProveedorCommand, Result>
{
    public async Task<Result> Handle(AnularPagoProveedorCommand request, CancellationToken cancellationToken)
    {
        var empleado = currentUser.GetEmpleadoId();
        if (empleado.IsFailure)
        {
            return Result.Failure(empleado.Error, 403);
        }

        var cuenta = await CuentaPorPagarCarga.CargarAsync(context, sucursalAccess, request.CuentaId, cancellationToken);
        if (cuenta.IsFailure)
        {
            return Result.Failure(cuenta.Error, cuenta.StatusCode);
        }

        var result = cuenta.Value!.AnularPago(request.PagoId, empleado.Value, DateTimeOffset.UtcNow);
        if (result.IsFailure)
        {
            return result;
        }

        _ = await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
