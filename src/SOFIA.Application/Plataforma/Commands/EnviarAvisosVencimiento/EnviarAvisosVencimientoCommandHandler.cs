using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Application.Plataforma.Notifications;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Plataforma.Commands.EnviarAvisosVencimiento;

public class EnviarAvisosVencimientoCommandHandler(
    IApplicationDbContext context,
    IEmailSender emailSender,
    IPlatformNotificationSettings settings) : IRequestHandler<EnviarAvisosVencimientoCommand, Result<AvisosVencimientoResultDto>>
{
    private static readonly TimeSpan SendTimeout = TimeSpan.FromSeconds(30);

    private sealed record Destino(Guid Id, string Nombre, string Ruc, EstadoEmpresa Estado, DateTimeOffset Vencimiento, int DiasRestantes, List<string> Correos);

    private sealed record AvisosTrasVencer(bool Vencida, DateOnly? Primero, DateOnly? Ultimo);

    private int _enviados;
    private int _fallidos;

    public async Task<Result<AvisosVencimientoResultDto>> Handle(EnviarAvisosVencimientoCommand request, CancellationToken cancellationToken)
    {
        var ahora = DateTimeOffset.UtcNow;
        (_enviados, _fallidos) = (0, 0);
        var porVencer = await EmpresasPorVencerAsync(ahora, cancellationToken);
        var pago = await context.PlataformaConfiguracionesPago.AsNoTracking().FirstOrDefaultAsync(cancellationToken);

        foreach (var empresa in porVencer)
        {
            await AvisarPorVencerAsync(empresa, pago, cancellationToken);
        }

        var porEliminar = await AvisarVencidasAsync(ahora, pago, cancellationToken);
        var resumenEnviado = await EnviarResumenAsync(ahora, porVencer, porEliminar, cancellationToken);
        return Result.Success(new AvisosVencimientoResultDto(_enviados, resumenEnviado, _fallidos));
    }

    private async Task AvisarPorVencerAsync(Destino empresa, PlataformaConfiguracionPago? pago, CancellationToken cancellationToken)
    {
        var hito = AvisoEnviado.HitoPara(empresa.DiasRestantes);
        if (hito is null || empresa.Correos.Count == 0 || await YaEnviadoAsync(AvisoEnviado.DeEmpresa(empresa.Id, empresa.Vencimiento, hito.Value), cancellationToken))
        {
            return;
        }

        _ = await AvisarAsync(empresa, hito.Value, correo => AvisoVencimientoEmail.Build(correo, empresa.Nombre, empresa.Estado, empresa.Vencimiento, empresa.DiasRestantes, pago));
    }

    // Mails the expired companies and returns the ones whose data may be deleted soon, for the owner's summary
    private async Task<List<EmpresaPorEliminarResumen>> AvisarVencidasAsync(DateTimeOffset ahora, PlataformaConfiguracionPago? pago, CancellationToken cancellationToken)
    {
        var hoy = AvisoEnviado.DiaEnPeru(ahora);
        var vencidas = await EmpresasVencidasAsync(ahora, cancellationToken);
        var previos = await AvisosTrasVencerAsync(vencidas, cancellationToken);
        List<EmpresaPorEliminarResumen> porEliminar = [];
        foreach (var empresa in vencidas)
        {
            var avisos = await AvisarVencidaAsync(empresa, AvisosDeEsteVencimiento(empresa, previos[empresa.Id]), hoy, pago);
            var eliminacion = AvisoEnviado.FechaEliminacion(empresa.Vencimiento, avisos.Primero, avisos.Ultimo);
            var faltan = eliminacion.DayNumber - hoy.DayNumber;
            if (faltan is >= 0 and <= AvisoEnviado.DiasPrimerAvisoEliminacion)
            {
                porEliminar.Add(new EmpresaPorEliminarResumen(empresa.Nombre, empresa.Ruc, string.Join(", ", empresa.Correos), eliminacion, faltan));
            }
        }

        return porEliminar;
    }

    private async Task<AvisosTrasVencer> AvisarVencidaAsync(Destino empresa, AvisosTrasVencer avisos, DateOnly hoy, PlataformaConfiguracionPago? pago)
    {
        var hito = AvisoEnviado.HitoTrasVencer(empresa.Vencimiento, hoy, avisos.Vencida, avisos.Primero, avisos.Ultimo);
        if (hito is null || empresa.Correos.Count == 0)
        {
            return avisos;
        }

        var conHoy = hito.Value switch
        {
            AvisoEnviado.HitoPrimerAvisoEliminacion => avisos with { Primero = hoy },
            AvisoEnviado.HitoUltimoAvisoEliminacion => avisos with { Ultimo = hoy },
            _ => avisos with { Vencida = true }
        };
        var fecha = AvisoEnviado.FechaEliminacion(empresa.Vencimiento, conHoy.Primero, conHoy.Ultimo);
        var dias = fecha.DayNumber - hoy.DayNumber;
        var entregado = await AvisarAsync(empresa, hito.Value, correo => AvisoPostVencimientoEmail.Build(correo, empresa.Nombre, empresa.Estado, empresa.Vencimiento, fecha, dias, hito.Value, pago));
        return entregado ? conHoy : avisos;
    }

    private async Task<bool> EnviarResumenAsync(DateTimeOffset ahora, List<Destino> porVencer, List<EmpresaPorEliminarResumen> porEliminar, CancellationToken cancellationToken)
    {
        if (porVencer.Count + porEliminar.Count == 0 || string.IsNullOrWhiteSpace(settings.OwnerRecipient) || await YaEnviadoAsync(AvisoEnviado.ResumenDelDia(ahora), cancellationToken))
        {
            return false;
        }

        var filas = porVencer
            .Select(e => new EmpresaPorVencerResumen(e.Nombre, e.Ruc, string.Join(", ", e.Correos), e.Estado, e.Vencimiento, e.DiasRestantes))
            .ToList();
        if (!await EnviarAsync(ResumenVencimientosEmail.Build(settings.OwnerRecipient, filas, porEliminar)))
        {
            _fallidos++;
            return false;
        }

        await RegistrarAsync(AvisoEnviado.ResumenDelDia(ahora));
        return true;
    }

    private async Task<List<Destino>> EmpresasPorVencerAsync(DateTimeOffset ahora, CancellationToken cancellationToken)
    {
        var limite = ahora.AddDays(AvisoEnviado.DiasPrimerAviso + 1);
        var destinos = await DestinosAsync(
            EmpresasDeTodos().Where(e => (e.Estado == EstadoEmpresa.TrialActivo || e.Estado == EstadoEmpresa.Activo) && e.FechaVencimiento > ahora && e.FechaVencimiento <= limite),
            ahora,
            cancellationToken);
        return [.. destinos.Where(d => d.DiasRestantes <= AvisoEnviado.DiasPrimerAviso)];
    }

    // Any state counts: a suspended or cancelled company keeps its data for the same time once its date passes
    private Task<List<Destino>> EmpresasVencidasAsync(DateTimeOffset ahora, CancellationToken cancellationToken) =>
        DestinosAsync(EmpresasDeTodos().Where(e => e.FechaVencimiento <= ahora), ahora, cancellationToken);

    // Reads every company: there is no signed-in tenant in a scheduled run
    private IQueryable<Empresa> EmpresasDeTodos() => context.Empresas.IgnoreQueryFilters([QueryFilters.Tenant]).AsNoTracking();

    private async Task<List<Destino>> DestinosAsync(IQueryable<Empresa> consulta, DateTimeOffset ahora, CancellationToken cancellationToken)
    {
        var empresas = await consulta
            .OrderBy(e => e.FechaVencimiento)
            .ThenBy(e => e.Nombre)
            .ToListAsync(cancellationToken);

        var ids = empresas.Select(e => (Guid?)e.Id).ToList();
        var cuentas = await context.Cuentas
            .IgnoreQueryFilters([QueryFilters.Tenant])
            .AsNoTracking()
            .Include(c => c.Empleado)
            .Include(c => c.Roles)
            .Where(c => ids.Contains(c.TenantId) && c.CuentaActiva)
            .ToListAsync(cancellationToken);

        return [.. empresas
            .Select(e => new Destino(
                e.Id,
                e.Nombre,
                e.RUC?.Value ?? "-",
                e.Estado,
                e.FechaVencimiento,
                AvisoEnviado.DiasRestantes(e.FechaVencimiento, ahora),
                [.. cuentas
                    .Where(c => c.TenantId == e.Id && c.EsAdmin && c.Empleado is { IsDeleted: false, Email: not null })
                    .Select(c => c.Empleado!.Email!)
                    .Distinct()]))];
    }

    private async Task<ILookup<Guid, AvisoEnviado>> AvisosTrasVencerAsync(List<Destino> vencidas, CancellationToken cancellationToken)
    {
        var ids = vencidas.Select(e => (Guid?)e.Id).ToList();
        var avisos = await context.AvisosEnviados
            .IgnoreQueryFilters([QueryFilters.Tenant])
            .AsNoTracking()
            .Where(a => ids.Contains(a.EmpresaId) && a.Dias < 0)
            .ToListAsync(cancellationToken);
        return avisos.ToLookup(a => a.EmpresaId!.Value);
    }

    // Notices about an earlier expiry do not count: renewing starts the whole sequence over
    private static AvisosTrasVencer AvisosDeEsteVencimiento(Destino empresa, IEnumerable<AvisoEnviado> previos)
    {
        var fecha = AvisoEnviado.DiaEnPeru(empresa.Vencimiento);
        var dias = previos.Where(a => a.Fecha == fecha).ToDictionary(a => a.Dias, a => AvisoEnviado.DiaEnPeru(a.CreatedAt));
        return new AvisosTrasVencer(
            dias.ContainsKey(AvisoEnviado.HitoVencida),
            dias.TryGetValue(AvisoEnviado.HitoPrimerAvisoEliminacion, out var primero) ? primero : null,
            dias.TryGetValue(AvisoEnviado.HitoUltimoAvisoEliminacion, out var ultimo) ? ultimo : null);
    }

    private Task<bool> YaEnviadoAsync(AvisoEnviado aviso, CancellationToken cancellationToken) =>
        context.AvisosEnviados
            .IgnoreQueryFilters([QueryFilters.Tenant])
            .AnyAsync(a => a.EmpresaId == aviso.EmpresaId && a.Fecha == aviso.Fecha && a.Dias == aviso.Dias, cancellationToken);

    // Recorded only once delivered, so a failed one is tried again on the next run
    private async Task<bool> AvisarAsync(Destino empresa, int hito, Func<string, EmailMessage> mensaje)
    {
        var entregado = false;
        foreach (var correo in empresa.Correos)
        {
            entregado |= await EnviarAsync(mensaje(correo));
        }

        if (!entregado)
        {
            _fallidos++;
            return false;
        }

        await RegistrarAsync(AvisoEnviado.DeEmpresa(empresa.Id, empresa.Vencimiento, hito));
        _enviados++;
        return true;
    }

    // Saved one by one, and even if the caller gave up: the mail is already gone
    private async Task RegistrarAsync(AvisoEnviado aviso)
    {
        _ = context.AvisosEnviados.Add(aviso);
        _ = await context.SaveChangesAsync(CancellationToken.None);
    }

    private async Task<bool> EnviarAsync(EmailMessage mensaje)
    {
        try
        {
            using var limite = new CancellationTokenSource(SendTimeout);
            return (await emailSender.SendAsync(mensaje, limite.Token)).IsSuccess;
        }
        catch (Exception ex) when (ex is OperationCanceledException or FormatException)
        {
            return false;
        }
    }
}
