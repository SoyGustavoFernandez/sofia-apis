using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Behaviors;
using SOFIA.Application.Common.Extensions;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Application.Compras.Common;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Compras.Commands;

public record CrearOrdenCompraCommand(
    Guid SucursalId,
    Guid ProveedorId,
    DateOnly? FechaEntregaEsperada,
    string? Notas,
    List<LineaOrdenInput> Lineas) : ICommand<Guid>;

public record EditarOrdenCompraCommand(
    Guid Id,
    Guid SucursalId,
    Guid ProveedorId,
    DateOnly? FechaEntregaEsperada,
    string? Notas,
    List<LineaOrdenInput> Lineas) : ICommand;

public class LineaOrdenInputValidator : AbstractValidator<LineaOrdenInput>
{
    public LineaOrdenInputValidator()
    {
        _ = RuleFor(l => l.ProductoId).NotEmpty();
        _ = RuleFor(l => l.Cantidad).GreaterThan(0).LessThanOrEqualTo(OrdenCompra.CantidadBaseMaxima).PrecisionScale(12, 4, true);
        _ = RuleFor(l => l.CostoUnitario).InclusiveBetween(0, 9_999_999m);
    }
}

public class CrearOrdenCompraValidator : AbstractValidator<CrearOrdenCompraCommand>
{
    public CrearOrdenCompraValidator()
    {
        _ = RuleFor(v => v.SucursalId).NotEmpty();
        _ = RuleFor(v => v.ProveedorId).NotEmpty();
        _ = RuleFor(v => v.Notas).MaximumLength(OrdenCompra.NotasMaxLength);
        _ = RuleFor(v => v.Lineas).NotEmpty().Must(l => l.Count <= 200);
        _ = RuleForEach(v => v.Lineas).SetValidator(new LineaOrdenInputValidator());
    }
}

public class EditarOrdenCompraValidator : AbstractValidator<EditarOrdenCompraCommand>
{
    public EditarOrdenCompraValidator()
    {
        _ = RuleFor(v => v.Id).NotEmpty();
        _ = RuleFor(v => v.SucursalId).NotEmpty();
        _ = RuleFor(v => v.ProveedorId).NotEmpty();
        _ = RuleFor(v => v.Notas).MaximumLength(OrdenCompra.NotasMaxLength);
        _ = RuleFor(v => v.Lineas).NotEmpty().Must(l => l.Count <= 200);
        _ = RuleForEach(v => v.Lineas).SetValidator(new LineaOrdenInputValidator());
    }
}

public class CrearOrdenCompraHandler(IApplicationDbContext context, ISucursalAccess sucursalAccess, ICurrentUser currentUser)
    : IRequestHandler<CrearOrdenCompraCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(CrearOrdenCompraCommand request, CancellationToken cancellationToken)
    {
        var empleado = currentUser.GetEmpleadoId();
        var empresa = currentUser.GetEmpresaId();
        if (empleado.IsFailure || empresa.IsFailure)
        {
            return Result.Failure<Guid>(empleado.IsFailure ? empleado.Error : empresa.Error, 403);
        }

        if (!await sucursalAccess.CanAccessAsync(request.SucursalId, cancellationToken))
        {
            return Result.Failure<Guid>(CompraAccess.SucursalNoPermitida, 403);
        }

        var lineas = await OrdenCompraLineas.ResolverAsync(context, request.SucursalId, request.ProveedorId, request.Lineas, cancellationToken);
        if (lineas.IsFailure)
        {
            return Result.Failure<Guid>(lineas.Error, lineas.StatusCode);
        }

        // Serialises numbering per company until the transaction ends
        await context.BloquearEmpresaAsync(empresa.Value, cancellationToken);
        var ultimo = await context.OrdenesCompra
            .IgnoreQueryFilters([QueryFilters.SoftDelete])
            .MaxAsync(o => (int?)o.Numero, cancellationToken) ?? 0;

        var orden = OrdenCompra.Create(ultimo + 1, request.SucursalId, request.ProveedorId, empleado.Value,
            request.FechaEntregaEsperada, request.Notas, lineas.Value!);
        if (orden.IsFailure)
        {
            return Result.Failure<Guid>(orden.Error);
        }

        _ = context.OrdenesCompra.Add(orden.Value!);
        _ = await context.SaveChangesAsync(cancellationToken);

        return Result.Success(orden.Value!.Id, 201);
    }
}

public class EditarOrdenCompraHandler(IApplicationDbContext context, ISucursalAccess sucursalAccess)
    : IRequestHandler<EditarOrdenCompraCommand, Result>
{
    public async Task<Result> Handle(EditarOrdenCompraCommand request, CancellationToken cancellationToken)
    {
        var cargada = await CompraAccess.CargarAsync(
            context.OrdenesCompra.AsTracking().Include(o => o.Detalles), sucursalAccess, request.Id, cancellationToken);
        if (cargada.IsFailure)
        {
            return Result.Failure(cargada.Error, cargada.StatusCode);
        }

        if (!await sucursalAccess.CanAccessAsync(request.SucursalId, cancellationToken))
        {
            return Result.Failure(CompraAccess.SucursalNoPermitida, 403);
        }

        var lineas = await OrdenCompraLineas.ResolverAsync(context, request.SucursalId, request.ProveedorId, request.Lineas, cancellationToken);
        if (lineas.IsFailure)
        {
            return Result.Failure(lineas.Error, lineas.StatusCode);
        }

        var orden = cargada.Value!;
        var anteriores = orden.Detalles.ToList();
        var result = orden.Editar(request.SucursalId, request.ProveedorId, request.FechaEntregaEsperada, request.Notas, lineas.Value!);
        if (result.IsFailure)
        {
            return result;
        }

        context.OrdenesCompraDetalle.RemoveRange(anteriores);
        context.OrdenesCompraDetalle.AddRange(orden.Detalles);
        _ = await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
