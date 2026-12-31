using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Extensions;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Application.Legal;
using SOFIA.Application.Security;
using SOFIA.Application.Security.Commands.Login;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;
using SOFIA.Domain.ValueObjects;
using DomainRefreshToken = SOFIA.Domain.Entities.RefreshToken;

namespace SOFIA.Application.Empresas.Commands.RegistrarEmpresa;

public class RegistrarEmpresaCommandHandler(
    IApplicationDbContext context,
    IPasswordHasher passwordHasher,
    IJwtProvider jwtProvider,
    INuevaEmpresaNotifier notifier,
    ICurrentUser currentUser,
    IPermissionCatalog permissionCatalog) : IRequestHandler<RegistrarEmpresaCommand, Result<LoginResult>>
{
    private static readonly TimeSpan RefreshTokenLifetime = TimeSpan.FromDays(7);

    public async Task<Result<LoginResult>> Handle(RegistrarEmpresaCommand request, CancellationToken cancellationToken)
    {
        var rucResult = Ruc.Create(request.RUC);
        if (rucResult.IsFailure)
        {
            return Result.Failure<LoginResult>(rucResult.Error);
        }

        var rucVo = rucResult.Value!;
        // Anonymous sign-up: RUC and username uniqueness are global, not per tenant
        var rucTomado = await context.Empresas
            .IgnoreQueryFilters([QueryFilters.Tenant])
            .AnyAsync(e => e.RUC == rucVo && !e.IsDeleted, cancellationToken);
        if (rucTomado)
        {
            return Result.Failure<LoginResult>(Error.Conflict("Empresa.RUC.Duplicado", "A company with this RUC is already registered."), 409);
        }

        var usuarioTomado = await context.Cuentas
            .IgnoreQueryFilters([QueryFilters.Tenant])
            .AnyAsync(c => c.NombreUsuario == request.Usuario && !c.IsDeleted, cancellationToken);
        if (usuarioTomado)
        {
            return Result.Failure<LoginResult>(Error.Conflict("Auth.DuplicateUsername", "Username is already in use."), 409);
        }

        var entityResult = CreateEntityChain(request, passwordHasher);
        if (entityResult.IsFailure)
        {
            return Result.Failure<LoginResult>(entityResult.Error);
        }

        var (empresa, sucursal, empleado, cuenta, rolAdmin) = entityResult.Value;

        cuenta.AddRol(rolAdmin);

        _ = context.Roles.Add(rolAdmin);
        AddRolesBase(context, empresa.Id, permissionCatalog.All);
        _ = context.Empresas.Add(empresa);
        _ = context.Sucursales.Add(sucursal);
        _ = context.Empleados.Add(empleado);
        _ = context.Cuentas.Add(cuenta);
        _ = context.AceptacionesTerminos.Add(AceptacionTerminos.Create(
            empresa.Id, cuenta.Id, request.Usuario, TerminosVigentes.Version, currentUser.ClientIpAddress));

        // Anonymous sign-up has no tenant in context, so the starting units name their company explicitly
        foreach (var (codigo, descripcion) in UnidadMedida.Basicas)
        {
            _ = context.UnidadesMedida.Add(UnidadMedida.Create(codigo, descripcion, empresa.Id).Value!);
        }

        // Lets the company charge its first sale right away; the numbering can be changed until a receipt is issued
        _ = context.SUNATSeriesFiscales.Add(SunatSerieFiscal.Create(
            sucursal.Id, TipoComprobante.Boleta, SerieBoletaInicial, 0, SunatSerieFiscal.EstadoActiva, empresa.Id).Value!);

        // Same session pair as login, so the new admin can silently refresh instead of re-logging in
        var (rawToken, tokenHash) = TokenHasher.GenerateRefreshToken();
        var expiry = DateTimeOffset.UtcNow.Add(RefreshTokenLifetime);
        _ = context.RefreshTokens.Add(DomainRefreshToken.Create(cuenta.Id, tokenHash, expiry));
        context.RegistrarEvento(empleado.Id, AuditTablas.Empresas, empresa.Id, AuditEventos.EmpresaRegistrar, currentUser.ClientIpAddress, empresa.Id);

        _ = await context.SaveChangesAsync(cancellationToken);

        // Told only once the company exists; the notifier never throws
        await notifier.NotificarAsync(new NuevaEmpresaAviso(
            empresa.Nombre, rucVo.Value, empleado.Nombre_Completo, empleado.Email ?? request.AdminEmail, DateTimeOffset.UtcNow));

        var accessToken = jwtProvider.Generate(cuenta, empresa.Id, sucursal.Id);
        return Result.Success(new LoginResult(accessToken, rawToken, expiry), 201);
    }

    private const string SerieBoletaInicial = "B001";

    // Matched by name only, so a numeric value in the link is ignored
    private static PlanSuscripcion PlanDe(string? id) =>
        Enum.GetValues<PlanSuscripcion>()
            .Where(p => string.Equals(p.ToString(), id, StringComparison.OrdinalIgnoreCase))
            .DefaultIfEmpty(PlanSuscripcion.Farmacia)
            .First();

    private static void AddRolesBase(IApplicationDbContext context, Guid empresaId, IReadOnlyList<(string Module, string Action)> catalogo)
    {
        // Anonymous sign-up has no tenant in context, so each role and permission names its company explicitly
        foreach (var definicion in RolesBase.Crear(catalogo))
        {
            var rol = Rol.Create(definicion.Nombre, definicion.Descripcion, definicion.NivelJerarquia, empresaId).Value!;
            _ = context.Roles.Add(rol);
            foreach (var (modulo, accion) in definicion.Permisos)
            {
                _ = context.PermisosRol.Add(PermisoRol.Create(rol.Id, modulo, accion, empresaId).Value!);
            }
        }
    }

    private static Result<(Empresa, Sucursal, Empleado, Cuenta, Rol)> CreateEntityChain(RegistrarEmpresaCommand request, IPasswordHasher passwordHasher)
    {
        var empresaResult = Empresa.Create(request.NombreEmpresa, request.RUC, PlanDe(request.Plan));
        if (empresaResult.IsFailure)
        {
            return Result.Failure<(Empresa, Sucursal, Empleado, Cuenta, Rol)>(empresaResult.Error);
        }

        var empresa = empresaResult.Value!;

        var nombreSede = string.IsNullOrWhiteSpace(request.NombreSede) ? "Sede Principal" : request.NombreSede;
        var direccionSede = request.DireccionSede.Trim();

        // Without a licence number the main branch is created with it empty, to be completed later in Sucursales
        var sucursalResult = string.IsNullOrWhiteSpace(request.NumeroLicencia)
            ? Sucursal.CreateSedePrincipal(nombreSede, direccionSede, empresa.Id)
            : Sucursal.Create(nombreSede, direccionSede, request.NumeroLicencia.Trim(), empresaId: empresa.Id);
        if (sucursalResult.IsFailure)
        {
            return Result.Failure<(Empresa, Sucursal, Empleado, Cuenta, Rol)>(sucursalResult.Error);
        }

        var sucursal = sucursalResult.Value!;

        var empleadoResult = Empleado.Create(
            sucursal.Id, request.AdminNombres, request.AdminApellidoPaterno, request.AdminApellidoMaterno, tenantId: empresa.Id, email: request.AdminEmail);
        if (empleadoResult.IsFailure)
        {
            return Result.Failure<(Empresa, Sucursal, Empleado, Cuenta, Rol)>(empleadoResult.Error);
        }

        var empleado = empleadoResult.Value!;

        var passwordHash = passwordHasher.Hash(request.Password);
        var cuentaResult = Cuenta.Create(empleado.Id, request.Usuario, passwordHash, tenantId: empresa.Id, requiereCambioClave: false);
        if (cuentaResult.IsFailure)
        {
            return Result.Failure<(Empresa, Sucursal, Empleado, Cuenta, Rol)>(cuentaResult.Error);
        }

        // Each company gets its own Admin role so its privileges never reach other tenants
        var rolResult = Rol.Create(Rol.AdminRoleName, "Administrador de la empresa", tenantId: empresa.Id);
        return rolResult.IsFailure
            ? Result.Failure<(Empresa, Sucursal, Empleado, Cuenta, Rol)>(rolResult.Error)
            : Result.Success<(Empresa, Sucursal, Empleado, Cuenta, Rol)>((empresa, sucursal, empleado, cuentaResult.Value!, rolResult.Value!));
    }
}
